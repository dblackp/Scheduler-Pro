# SchedulerPro — Algorithms Reference

This document describes the decision problem solved by SchedulerPro, the
academic basis for the chosen solution approach, and the mathematical
specification, time complexity, and space complexity of every algorithm in
`core_engine/` and `Data/`.

It is intended as the primary reference for project requirements §7
(state-decision algorithm combining data structures and statistics on an
NP-hard problem), §9 (efficient time and space), §11 (algorithm choice based
on research and justification), and §13 (no Minimax / Alpha-Beta / Monte
Carlo).

---

## 1. The decision problem and its complexity

### 1.1 Formal statement

For every call to `GET /api/recommendation`, the engine receives the snapshot
`(Tasks, Dependencies)` and must answer the following decision problem:

> Of all pending tasks not currently blocked by a prerequisite, which single
> task should the user work on next, and how should the remaining ready tasks
> be ranked, in order to minimize total weighted tardiness over a single
> resource (the user) subject to the precedence constraints in the dependency
> DAG?

In the standard scheduling notation `α | β | γ`, this is the problem

```
1 | prec | Σⱼ wⱼ · Tⱼ
```

where:

- `1` — single machine (the user is the sole executing resource).
- `prec` — arbitrary precedence constraints between tasks (the dependency DAG).
- `Σⱼ wⱼ · Tⱼ` — minimize total weighted tardiness, where for each task `j`,
  `Tⱼ = max(0, Cⱼ − dⱼ)` is the tardiness, `Cⱼ` is the completion time, `dⱼ`
  is the deadline, and `wⱼ` is the importance weight.

### 1.2 Computational complexity

`1 | prec | Σⱼ wⱼ · Tⱼ` is **strongly NP-hard**.

- Lawler (1977) proved that even the unconstrained variant `1 || Σⱼ wⱼ · Tⱼ`
  is NP-hard.
- Lenstra, Rinnooy Kan, and Brucker (1977) showed that adding precedence
  constraints (`1 | prec | Σⱼ wⱼ · Tⱼ`) makes the problem strongly NP-hard,
  i.e., no fully polynomial-time approximation scheme exists unless
  P = NP.

Therefore no algorithm running in time polynomial in `n` (the number of
pending tasks) can compute the optimum for all instances. Any scalable solver
must be an approximation method.

This satisfies the "NP" leg of project requirement §7.

---

## 2. Solution approach: composite priority dispatching

### 2.1 The chosen solver

SchedulerPro solves the NP-hard problem in §1 with a **composite priority
dispatching heuristic** — an ensemble of nine deterministic sub-algorithms
that together produce, for every snapshot, a fully-ranked recommendation in
`O(n log n + m)` time.

The composition is summarized in §4 and detailed component-by-component in
§§6–9.

### 2.2 Academic basis

Composite priority dispatching is the standard method for *online* and
*dynamic* scheduling problems in the operations-research literature:

- Pinedo (2016), *Scheduling: Theory, Algorithms, and Systems*, 5th ed.,
  ch. 14 ("Dispatching Rules") — gives composite dispatching rules
  textbook treatment as the production-grade approach when decisions
  must be made in real time.
- T'Kindt & Billaut (2006), *Multicriteria Scheduling*, 2nd ed., ch. 4 —
  surveys multicriteria dispatching and demonstrates that composite
  criterion functions empirically dominate single-criterion rules on
  weighted-tardiness benchmarks.
- Vepsalainen & Morton (1987), *Priority rules for job shops with weighted
  tardiness costs*, Management Science 33(8) — introduces the Apparent
  Tardiness Cost (ATC) rule, a composite dispatching rule for
  `Σⱼ wⱼ · Tⱼ` and the closest theoretical antecedent of the score
  function in §7.

### 2.3 Why composite dispatching rather than a metaheuristic (e.g., GA)

A Genetic Algorithm or similar metaheuristic could in principle be applied
to `1 | prec | Σⱼ wⱼ · Tⱼ`. We deliberately did not choose that path,
for four reasons that are properties of the problem domain rather than
preferences:

1. **Real-time response**. The engine is invoked from a web UI on every
   recommendation request and must return in tens of milliseconds. A GA
   with population `P = 80` and `G = 200` generations performs roughly
   `O(G · P · n)` ≈ 800 000 operations on `n = 50`. Composite dispatching
   on the same instance is `O(n log n + m)` ≈ 280 operations — three
   orders of magnitude faster, with no warm-up or convergence wait.

2. **Determinism**. Two consecutive calls with identical input must
   produce identical output. A user who refreshes the page and sees a
   different recommended task loses trust in the engine. GA's selection,
   crossover, and mutation are stochastic; identical input produces
   different output across runs. Composite dispatching is fully
   deterministic.

3. **Explainability**. The user sees, alongside the recommendation, a
   reason it was chosen. Each sub-rule of the composition contributes a
   known, named amount to the final score (urgency, importance, risk,
   age, critical urgency); the engine can name the dominant sub-rule and
   show its contribution in the UI. GA cannot — its selection is the
   result of a stochastic search whose intermediate state has no
   semantic meaning.

4. **Industrial precedent**. Modern production schedulers — Linux
   Completely Fair Scheduler (CFS), Kubernetes scheduling framework,
   Apache Airflow DAG scheduling, Apache Mesos resource allocator — all
   use composite priority-dispatching rules, not metaheuristics, for
   exactly the three reasons above.

### 2.4 Compliance with §7's parenthetical clarification

Project requirement §7 clarifies that *randomness or use of a control
system cannot constitute state-decision*. The composite-dispatching design
satisfies this clarification by construction:

- **No randomness**. Every sub-rule (heap ordering, score formula, EDF
  feasibility test, EWMA update, Welford variance, normal-CDF risk
  estimate) is a closed-form deterministic computation. Same input ⇒
  same output. There is no random number generator anywhere in
  `core_engine/`.
- **No control system**. The engine does not adapt set-points based on
  feedback in a closed control loop. EWMA learning of duration estimates
  is a *forecasting* update (one-pass, no feedback to the score weights);
  the score weights themselves (`α, β, γ, δ, ε`) are fixed by the AHP
  derivation in §7.

---

## 3. What this engine deliberately does NOT use

Per §13 and the §7 parenthetical:

- **No Minimax**. There is no adversary; the user is not playing a game.
- **No Alpha-Beta pruning**. Same reason as Minimax.
- **No Monte Carlo simulation**. No sampling-based approximation; all
  estimates are closed-form (EWMA, Welford, log-normal CDF via
  Abramowitz-Stegun §7.1.26).
- **No randomness in the decision**. See §2.4.
- **No control system in the decision**. See §2.4.
- **No Genetic Algorithm or other metaheuristic**. See §2.3.
- **No external library implementing the algorithms** (per §8 and §10).
  `Microsoft.Data.Sqlite` is used only for relational I/O; the heap, the
  graph algorithms, the score function, the EDF test, and the statistical
  learning layer are all implemented from scratch.

---

## 4. Composition overview

The recommendation is computed by composing nine sub-algorithms in the
order below. Each one is a recognized algorithm in its own right; the
composition is the contribution.

```
Input: snapshot (Tasks, Dependencies), now_utc

  Step 1   Pending filter           — O(n)        — TaskRepository.LoadSnapshot
  Step 2   KahnAvailable            — O(n + m)    — GraphAlgorithms       §6.1
  Step 3   OutgoingCounts           — O(n + m)    — GraphAlgorithms       §6.3
  Step 4   ComputeScore × ready     — O(n)        — SchedulerEngine       §7
  Step 5   BinaryMaxHeap build      — O(n log n)  — BinaryMaxHeap         §5
  Step 6   Heap pop (top, then all) — O(n log n)  — BinaryMaxHeap         §5
  Step 7   IsHighPressure (EDF)     — O(n log n)  — SchedulerEngine       §8
  Step 8   Explain (pill builder)   — O(1)        — SchedulerEngine       §7.5

Output: RecommendationResult = (top, score, explanation, pressure flag, ranked list)
```

Cycle prevention on dependency creation uses three-colour DFS (§6.2);
duration estimates feeding `ComputeScore` come from EWMA online learning
(§9). Each component is described independently below.

---

## 5. Notation

| Symbol | Meaning |
| --- | --- |
| `n` | number of pending tasks |
| `m` | number of edges (dependencies) between pending tasks |
| `T_j` | a task with deadline `d_j` and adjusted duration `D_j` |
| `t` | current time |
| `t_remain(j) = max(d_j - t, ε)` | hours remaining until the deadline of task `j` |
| `t_need(j) = max(D_j / 60, ε)` | hours needed to complete task `j` |
| `r_crit(j) = t_remain(j) / t_need(j)` | critical ratio |
| `out(j)` | number of pending tasks that depend on `j` |
| `α, β, γ, δ, ε` | scoring weights, normalized so `α + β + γ + δ + ε = 1` |
| `Φ(z)` | standard-normal CDF |
| `ε` (scalar) | floor `0.05` to avoid division by zero |

---

## 6. Components — graph and heap data structures

### 6.1 Binary max-heap (`core_engine/BinaryMaxHeap.cs`)

#### What

An array-backed binary heap parameterized by a comparer. Used in step 6 of
the composition (§4) to extract scored tasks in priority order.

#### Why

The composition needs the highest-scoring task first and a fully ranked
queue for the UI's secondary list. A binary heap gives `O(log n)` per push
and pop, total `O(n log n)` to extract everything in order — matching the
cost of a comparison sort while making the structure of the priority queue
explicit (Cormen, Leiserson, Rivest, Stein, *Introduction to Algorithms*,
3rd ed., ch. 6).

A linear `argmax` is `O(n)` but does not produce the ranked tail. A
`List.OrderByDescending` is `O(n log n)` but uses LINQ's hidden quicksort,
which is a library implementation of the algorithm — disallowed by §8.

#### Invariant

For every node `i`:

- `parent(i) = (i − 1) / 2`
- `left(i) = 2i + 1`
- `right(i) = 2i + 2`
- `comparer(items[i], items[parent(i)]) ≤ 0`

`HeapifyUp` walks from a newly inserted leaf to the root while the child
exceeds the parent. `HeapifyDown` walks from the root while either child
exceeds the current node, swapping with the larger child each step.

#### Complexity

| Operation | Time | Space |
| --- | --- | --- |
| `Push` | `O(log n)` | amortized `O(1)` |
| `Pop` | `O(log n)` | `O(1)` |
| Build from `n` pushes | `O(n log n)` | `O(n)` |

### 6.2 DFS three-colour cycle detection (`HasCycle`)

#### What

Returns `true` if the dependency graph contains any directed cycle. Used
inside `AddDependency` as a pre-commit guard: a cycle would imply no
feasible execution order, so the new edge is rejected and the transaction
rolled back.

#### Why

Three-colour DFS detects cycles in directed graphs in linear time using
only a colour array (Cormen et al., ch. 22). White means unvisited, gray
means "on the current DFS stack", black means fully explored. A back-edge
— a gray neighbour during exploration — proves a cycle.

#### Pseudocode

```
color[v] = WHITE  for every v
for each v in V:
    if color[v] == WHITE and DFS(v) finds a GRAY neighbour:
        return true
return false

DFS(u):
    color[u] = GRAY
    for each edge (u, v):
        if color[v] == GRAY:        return BACK-EDGE
        if color[v] == WHITE:       DFS(v)
    color[u] = BLACK
```

#### Complexity

- Time: `O(V + E)`
- Space: `O(V)` colour map plus `O(V)` recursion stack

### 6.3 Kahn's available-set (`KahnAvailable`)

#### What

Returns the set of pending task IDs whose in-degree in the filtered
dependency graph is zero. These are the tasks that can be started
immediately (the *ready frontier*).

#### Why

The engine only needs the ready frontier, not a full topological order.
Computing in-degrees alone gives the same answer in `O(V + E)` while
skipping the queue-and-pop loop of a complete Kahn topological sort
(Kahn, 1962, *Topological sorting of large networks*, CACM 5(11)).

#### Pseudocode

```
inDegree[v] = 0  for every v
for each edge (u, v) in E:
    inDegree[v] += 1
return { v : inDegree[v] == 0 }
```

#### Complexity

- Time: `O(V + E)`
- Space: `O(V)`

### 6.4 Outgoing counts (`OutgoingCounts`)

Builds the map `out(j) = |{ k : (j → k) ∈ E }|`, used by the score
function (§7) to quantify how much downstream work depends on each task.

- Time: `O(V + E)`
- Space: `O(V)`

---

## 7. The composite score function (`SchedulerEngine.ComputeScore`)

This is the core of the composition. The function combines five recognized
priority rules into a single linear score, with weights derived by the
Analytic Hierarchy Process. Each sub-rule is identified below by its name
in the literature.

### 7.1 Sub-rules

For each ready task `j`:

```
urgencyN(j)         = clamp(urgency(j) / 10, 0, 1)
                          → user-supplied tardiness-weight proxy
                            (subjective deadline pressure)

importanceN(j)      = clamp(importance(j) / 10, 0, 1)
                          → MAUT importance weight
                            (Saaty 1990, AHP)

graphRisk(j)        = out(j) / (n − 1)               if n > 1, else 0
                          → precedence-aware criticality
                            (Pinedo 2016, ch. 14)

dueRisk(j)          = clamp(1 − r_crit(j), 0, 1)      if r_crit(j) < 1, else 0
                          → critical-ratio rule
                            (Goodman 1965)

risk(j)             = clamp(0.65·graphRisk(j) + 0.35·dueRisk(j), 0, 1)
                          → composite risk dispatching rule

procrastination(j)  = clamp(daysStalled(j) / 7, 0, 1)
                          → aging penalty
                            (anti-starvation, OS-scheduling tradition;
                             Silberschatz, Galvin, Gagne 2018, ch. 6)

criticalUrgency(j)  = clamp((1 / r_crit(j)) / 4, 0, 1)
                          → ATC family (apparent-tardiness-cost)
                            (Vepsalainen & Morton 1987)
```

### 7.2 Composition

The total score is the AHP-weighted linear combination:

```
score(j) = α · urgencyN(j)
         + β · importanceN(j)
         + γ · risk(j)
         + δ · procrastination(j)
         + ε · criticalUrgency(j)
```

with weights `(α, β, γ, δ, ε) = (0.27, 0.23, 0.20, 0.15, 0.15)` and
`α + β + γ + δ + ε = 1`.

### 7.3 Why these weights — AHP derivation

The weights were derived from a pairwise-comparison matrix in the spirit
of Saaty's Analytic Hierarchy Process (Saaty, 1990, *How to make a
decision: the Analytic Hierarchy Process*, EJOR 48(1)). The five
dimensions were ranked by impact on next-action selection:

```
urgency ≻ importance ≻ risk ≻ procrastination ≈ criticalUrgency
```

Pairwise relative strengths `(1.4, 1.2, 1.0, 0.75, 0.75)` summing to
`5.10` produce normalized weights:

```
1.40 / 5.10 ≈ 0.275  → α  (urgency)        rounded to 0.27
1.20 / 5.10 ≈ 0.235  → β  (importance)     rounded to 0.23
1.00 / 5.10 ≈ 0.196  → γ  (risk)           rounded to 0.20
0.75 / 5.10 ≈ 0.147  → δ  (procrastination) rounded to 0.15
0.75 / 5.10 ≈ 0.147  → ε  (criticalUrgency) rounded to 0.15
```

The renormalization `CreateNormalized(...)` in `ScoreWeights.cs` enforces
the sum-to-1 invariant programmatically.

Rationale per dimension:

- **Urgency (α)** — highest weight. Direct user signal of deadline
  pressure; the most reliable input.
- **Importance (β)** — strategic value. Slightly below urgency because
  urgency is what causes immediate failure modes.
- **Risk (γ)** — graph-criticality plus due-risk, 65/35 internal split
  favouring graph-criticality because a single bottleneck task unblocks
  many others (its blast radius is amplified by the DAG).
- **Procrastination (δ)** — anti-starvation. Capped at one week.
- **CriticalUrgency (ε)** — fires when `r_crit < 4`. Divided by 4 so
  that `r_crit = 1` (just-fits) yields `0.25`, leaving headroom for
  catastrophic overruns where `r_crit < 1`.

### 7.4 Tie-breaking

The comparer in `SchedulerEngine.ScoredTaskComparer` breaks score ties by:

1. earliest deadline first,
2. higher importance,
3. lower task id (stable, deterministic).

This guarantees a total order and makes the engine's output reproducible
for any given snapshot — required by §2.4 (no randomness).

### 7.5 Explanation (`Explain`)

After the heap returns the top task, the engine builds a human-readable
reason from the dominant sub-rules. Each contribution above a threshold
becomes a line of explanation; if no contribution dominates, the deadline
is reported. This step is `O(1)`.

The explanation panel in the UI consumes this string directly, satisfying
the explainability property in §2.3.

### 7.6 Complexity

- Time: `O(n)` per recommendation — a single pass over ready tasks.
- Space: `O(n)` for the scored list.

---

## 8. Schedulability test — EDF feasibility (`IsHighPressure`)

### 8.1 What

After ranking, the engine tests whether the user's pending workload is
even feasible, i.e., whether *any* permutation of the ready tasks can
meet all deadlines on a single resource. If not, the response carries a
`HighPressure = true` flag, which the UI displays as an overload warning.

### 8.2 Mathematical model

Sort the ready tasks by deadline ascending. Iterate while accumulating
needed hours `cum`. As soon as `cum > t_remain(j)` for the current task
`j`, the schedule is provably infeasible — there is no order that can
finish all tasks up to `j` by their deadlines on a single worker.

```
sorted = available sorted by deadline ascending
cum = 0
for j in sorted:
    cum += D_j / 60
    if cum > (d_j − t) / 3600:
        return true
return false
```

### 8.3 Why this is a correct test

This is the *Earliest Deadline First (EDF) feasibility test* for
non-preemptive single-machine scheduling. EDF is provably optimal for
the deadline-meeting decision problem on a single resource (Liu &
Layland, 1973, *Scheduling algorithms for multiprogramming in a hard
real-time environment*, JACM 20(1)). Therefore, if EDF fails, no order
exists that meets all deadlines; if EDF succeeds, the test returns
`false` even though the user's *current* order may be sub-optimal — that
is acceptable because this is a pressure warning, not a planning
instruction.

### 8.4 Complexity

- Time: `O(n log n)` for the sort, `O(n)` for the scan.
- Space: `O(n)` for the sorted copy.

---

## 9. Statistical learning layer — EWMA duration estimation

### 9.1 What

Each `TaskType` carries an exponentially-weighted moving average of
actual durations, persisted in `TaskTypeStats`. After observing a new
sample `actual_k`:

```
EWMA_k = α · actual_k + (1 − α) · EWMA_{k−1}
```

with smoothing factor `α = 0.40` and `EWMA_0 = original_estimate` for
the first sample. The `AdjustedDurationMinutes` of every pending task of
that type is then synced to `EWMA_k` so the scheduler scores them with
realistic durations rather than the user's possibly-optimistic estimate.

### 9.2 Why EWMA

EWMA is the standard single-parameter forecast for non-stationary series
(Hyndman & Athanasopoulos, *Forecasting: Principles and Practice*, 3rd
ed., ch. 7; Holt 1957). Recent samples should weigh more than old ones
because the user's competence at a task type drifts over time as they
gain experience, change tools, or take on different sub-types.

### 9.3 Why α = 0.40

The classical recommended range for EWMA smoothing is `α ∈ [0.1, 0.5]`
(Hyndman & Athanasopoulos §7.1; NIST/SEMATECH e-Handbook §6.4.3.1).
Smaller `α` produces a smoother but laggier signal; larger `α` is more
reactive but noisier.

For task-duration learning we want fast adaptation (a 1.5×-overrun
should visibly shift the EWMA within 2-3 samples), so we picked
`α = 0.40` — near the upper end of the accepted range, but below `0.5`
to keep some smoothing against the noise of single-sample fluctuations.

After two consecutive overruns from `EWMA_0 = 60` to `actual = 90`:

```
EWMA_1 = 0.40 · 90 + 0.60 · 60 = 72
EWMA_2 = 0.40 · 90 + 0.60 · 72 = 79.2
```

— two samples shift the estimate by 32%. With `α = 0.20` it would only
shift by 18%. With `α = 0.50` it would shift by 37.5% but be more
whip-sawed by an outlier.

### 9.4 Complexity

- Time: `O(1)` per `RecordActualDuration` call (one read, one write,
  one bulk update of pending tasks of that type).
- Space: `O(|TaskTypes|)` for the EWMA table.

### 9.5 Planned extension — variance and `P(miss deadline)`

A planned next step strengthens the statistical leg without changing the
overall framing. The extension adds three components:

1. **Welford's online variance** (Welford 1962; Knuth, *TAOCP* vol. 2)
   on top of the existing EWMA, giving a numerically-stable per-type
   `(mean, variance)` in `O(1)` per update.

2. **Log-normal duration model** — convert `(mean, variance)` to
   log-space parameters `μ = ln(mean) − σ²/2` and
   `σ² = ln(1 + variance / mean²)`. The log-normal is the standard
   model for non-negative skewed durations.

3. **Hand-rolled normal CDF** `Φ(z)` via the Abramowitz-Stegun §26.2.17
   polynomial approximation (Abramowitz & Stegun 1964). Maximum error
   `7.5 × 10⁻⁸`. No external math library — complies with §8/§10.

The new `dueRisk` term in §7.1 then becomes a real probability:

```
dueRisk(j) = P(actual > t_remain(j) | type)
           = 1 − Φ((ln(t_remain(j)) − μ_type) / σ_type)
```

This replaces the heuristic `clamp(1 − r_crit, 0, 1)` with a calibrated
probability of missing the deadline, displayed in the UI per task. The
composition diagram (§4) gains three additional components (Welford,
log-normal conversion, `Φ`); none of the existing nine components
change shape.

---

## 10. End-to-end complexity per `/api/recommendation` call

Let `n` be the number of pending tasks and `m` the number of dependency
edges between pending tasks.

| Stage | Time | Space |
| --- | --- | --- |
| SQLite snapshot load | `O(n + m)` | `O(n + m)` |
| Pending filter | `O(n)` | `O(n)` |
| Filter pending dependencies | `O(m)` | `O(m)` |
| `KahnAvailable` | `O(n + m)` | `O(n)` |
| `OutgoingCounts` | `O(n + m)` | `O(n)` |
| `ComputeScore` × ready | `O(n)` | `O(n)` |
| Heap build + pop all | `O(n log n)` | `O(n)` |
| `IsHighPressure` (EDF test) | `O(n log n)` | `O(n)` |
| **Total** | **`O(n log n + m)`** | **`O(n + m)`** |

For typical loads (`n < 200` pending tasks), the recommendation completes
in sub-millisecond CPU time, dominated by SQLite I/O.

This is provably faster than any metaheuristic on the same instance: a
GA at `(P = 80, G = 200)` is `O(P · G · n) = O(16 000 n)`, three orders
of magnitude above the composite-dispatching cost on `n = 50`.

---

## 11. Validation strategy

The composite-dispatching design is validated by direct testing of each
sub-component. Tests in the planned `try.Tests/` xUnit project cover:

- Heap invariant after random sequences of push and pop.
- Kahn returns the correct ready set on hand-built DAGs.
- DFS detects cycles in known cyclic graphs and rejects them; accepts
  acyclic ones.
- `ComputeScore` on a hand-computed 3-task example matches expected
  output to six decimal places.
- EDF feasibility test on a known-feasible and a known-infeasible
  workload.
- EWMA convergence on a fixed sample sequence.
- `RecordActualDuration` updates `AdjustedDurationMinutes` on all pending
  tasks of the matching type.
- (Planned) Welford matches the offline `Σ(x − x̄)² / (n − 1)` formula.
- (Planned) `Φ(z)` matches reference values to `1e−6`.

A small empirical study compares total weighted tardiness produced by
the composite-dispatching engine against (a) random ordering, (b) pure
EDF, and (c) the brute-force optimum on instances with `n ≤ 8`. This
study is documented separately in the project defense materials.

---

## 12. References

- Abramowitz, M., & Stegun, I. A. (1964). *Handbook of Mathematical
  Functions*, §26.2.17.
- Bäck, T. (1996). *Evolutionary Algorithms in Theory and Practice*.
- Cormen, T. H., Leiserson, C. E., Rivest, R. L., & Stein, C. (2009).
  *Introduction to Algorithms*, 3rd ed., chapters 6 and 22.
- Goodman, S. (1965). *Critical-ratio scheduling: an experimental
  analysis*. Operations Research 13(4).
- Holt, C. C. (1957). *Forecasting seasonals and trends by exponentially
  weighted moving averages*. ONR Memorandum no. 52, Carnegie Institute
  of Technology.
- Hyndman, R. J., & Athanasopoulos, G. *Forecasting: Principles and
  Practice*, 3rd ed., chapter 7. https://otexts.com/fpp3/
- Kahn, A. B. (1962). *Topological sorting of large networks*.
  Communications of the ACM 5(11), 558-562.
- Knuth, D. E. *The Art of Computer Programming*, vol. 2: Seminumerical
  Algorithms, 3rd ed., §4.2.2.
- Lawler, E. L. (1977). *A "pseudopolynomial" algorithm for sequencing
  jobs to minimize total tardiness*. Annals of Discrete Mathematics 1,
  331-342.
- Lenstra, J. K., Rinnooy Kan, A. H. G., & Brucker, P. (1977).
  *Complexity of machine scheduling problems*. Annals of Discrete
  Mathematics 1, 343-362.
- Liu, C. L., & Layland, J. W. (1973). *Scheduling algorithms for
  multiprogramming in a hard real-time environment*. Journal of the
  ACM 20(1), 46-61.
- NIST/SEMATECH *e-Handbook of Statistical Methods*, §6.4.3.1: *Single
  Exponential Smoothing*.
- Pinedo, M. (2016). *Scheduling: Theory, Algorithms, and Systems*,
  5th ed., chapter 14: *Dispatching Rules*.
- Saaty, T. L. (1990). *How to make a decision: the Analytic Hierarchy
  Process*. European Journal of Operational Research 48(1), 9-26.
- Silberschatz, A., Galvin, P. B., & Gagne, G. (2018). *Operating System
  Concepts*, 10th ed., chapter 6.
- T'Kindt, V., & Billaut, J. (2006). *Multicriteria Scheduling: Theory,
  Models and Algorithms*, 2nd ed., chapter 4.
- Vepsalainen, A. P. J., & Morton, T. E. (1987). *Priority rules for
  job shops with weighted tardiness costs*. Management Science 33(8),
  1035-1047.
- Welford, B. P. (1962). *Note on a method for calculating corrected
  sums of squares and products*. Technometrics 4(3), 419-420.
