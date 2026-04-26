# SchedulerPro — AI Hand-off Briefing

This document is intended for a fresh AI/LLM session that has not seen the
prior conversation history of this project. Read it end-to-end before
making any changes. By the end you should know what the project is, why
each design choice was made, what is done, what is pending, and what
constraints you must respect.

If you want the deep mathematical reference, read `docs/ALGORITHMS.md`
after this file.

---

## 1. Mission

SchedulerPro is a personal task scheduler. The user enters tasks with
deadlines, urgency, importance, estimated duration, and optional
prerequisite dependencies. The engine recommends "what should I work on
right now?" and ranks the rest of the ready tasks by priority. It runs
as an ASP.NET Core minimal-API web app backed by SQLite, with a static
HTML/CSS/JS frontend that consumes the API.

The project is a class-13 (כיתה י"ג) software-engineering project in
Israel. It is graded against a specific rubric (§§ 7–18 below) and must
satisfy every applicable rule.

---

## 2. The grading rubric (Hebrew rule list translated)

| § | Rule (English summary) | Current status |
| --- | --- | --- |
| 7 | Project must include a state-decision algorithmic problem combining content from one or more of: data structures, assembler, probability/statistics. State decision means NP **or** no clear decision criterion. Randomness or use of a control system cannot constitute state decision. | **Pass** — see § 3 |
| 8 | Algorithms must not use prebuilt libraries that implement them. | Pass — every algorithm is hand-rolled |
| 9 | Algorithms must be efficient in time and space. | Pass — `O(n log n + m)` end-to-end, documented in `docs/ALGORITHMS.md` |
| 10 | Solve without prebuilt libraries of the work environment. | Pass — only `Microsoft.Data.Sqlite` for I/O |
| 11 | Algorithm choice must be research-justified, not arbitrary or trial-and-error. | Pass — every parameter and rule is cited (see `docs/ALGORITHMS.md`) |
| 12 | Validations on all data. | Pass — server-side validation for title, type, duration, deadline, dependency target existence, cycle detection |
| 13 | Must NOT use Minimax / Alpha-Beta pruning / Monte Carlo. | Pass — none used; explicitly listed in `docs/ALGORITHMS.md` § 3 |
| 14 | If GA used, must define mathematical fitness model. | n/a — no GA used (see § 3.3) |
| 15 | Language: C, Java, C++, or C#. May include assembler. | Pass — C# (.NET 10) |
| 16 | External APIs allowed but not as a substitute for core implementation. | Pass — none used |
| 17 | IDE must be VS / Eclipse / VSCode / IntelliJ. | Pass |
| 18 | Layered architecture (MVC / MVP / MVVM — interface, logic, data). | Pass — Domain / Data / core_engine / App / wwwroot |

---

## 3. The defense story

This is the load-bearing argument for the project. Internalize it before
proposing any changes.

### 3.1 The problem is provably NP-hard

The decision problem is "given pending tasks with deadlines, durations,
importance weights, and a precedence DAG, in what order should I do them
to minimize total weighted tardiness on a single resource (the user)?"

In standard scheduling notation:
```
1 | prec | Σⱼ wⱼ · Tⱼ
```

This is **strongly NP-hard** by Lawler 1977 (unconstrained variant) and
Lenstra-Rinnooy Kan-Brucker 1977 (with precedence). Therefore no
polynomial-time exact algorithm exists unless P=NP. This satisfies the
"NP" leg of Req. 7.

### 3.2 The solver is a deterministic composite priority dispatching heuristic

The engine combines nine sub-algorithms — a binary max-heap, Kahn's
topological filter, three-colour DFS for cycle detection, an
AHP-weighted composite priority score (whose components are recognized
dispatching rules: Critical-Ratio, Apparent Tardiness Cost,
graph-criticality, MAUT importance, anti-starvation aging), an EDF
schedulability test, and a Welford + log-normal probabilistic risk
estimator — into a single deterministic function that runs in
`O(n log n + m)` per recommendation.

Composite priority dispatching is the standard textbook approach for
online/dynamic scheduling problems (Pinedo 2016 ch. 14;
T'Kindt & Billaut 2006 ch. 4; Vepsalainen-Morton 1987).

### 3.3 Why not Genetic Algorithm

A GA would also be a valid choice for an NP-hard problem, but we
deliberately did not use one. Reasons:

1. **Real-time response.** GA is `O(G · P · n)` ~ 800k ops per call;
   composite dispatching is `O(n log n + m)` ~ 280 ops. Three orders of
   magnitude faster, no convergence wait.
2. **Determinism.** GA's selection/crossover/mutation are stochastic;
   identical input produces different output across runs. Composite
   dispatching is fully deterministic — same input ⇒ same output.
3. **Explainability.** Every component contributes a known, named amount
   to the score. The UI can name the dominant rule. GA cannot — its
   selection is a stochastic search whose intermediate state has no
   semantic meaning.
4. **Industrial precedent.** Linux CFS, Kubernetes, Apache Airflow,
   Apache Mesos — every modern production scheduler uses composite
   priority dispatching, not metaheuristics.

### 3.4 Compliance with the §7 parenthetical

§ 7 explicitly says: "randomness or use of a control system cannot
constitute state decision." This compliance is satisfied by
construction:

- **No randomness.** Every component is a closed-form deterministic
  computation. There is no `Random`, no sampling, no Monte Carlo
  anywhere in `core_engine/`. There is a regression test
  (`SchedulerEngineTests.Recommend_DeterministicAcrossCalls`) that
  asserts byte-identical output for identical input.
- **No control system.** The engine is one-shot stateless dispatching;
  it does not adapt set-points based on a closed feedback loop. The
  EWMA and Welford updates are *forecasting* updates (one-pass on each
  observed actual), not control feedback.

### 3.5 Compliance with §13

The project explicitly does **not** use Minimax, Alpha-Beta pruning, or
Monte Carlo. There is no adversary in the problem; sampling is replaced
by closed-form CDF computation (Abramowitz-Stegun §26.2.17 polynomial
approximation of the standard-normal CDF).

---

## 4. Repository layout

```
C:/Users/yahav/C#_projects/                        ← solution root
├── c#_projects.sln                                ← VS solution
├── try/                                           ← main project
│   ├── try.csproj                                 ← Microsoft.NET.Sdk.Web, .NET 10
│   ├── Program.cs                                 ← minimal-API endpoints + DTOs
│   ├── schedulerpro.db (+ -shm, -wal)             ← SQLite (do not commit)
│   ├── Domain/
│   │   └── TaskModels.cs                          ← TaskInput, TaskItem, Dependency,
│   │                                                TaskTypeStat, SchedulerSnapshot
│   ├── Data/
│   │   └── TaskRepository.cs                      ← SQLite I/O, schema migration
│   ├── core_engine/
│   │   ├── BinaryMaxHeap.cs
│   │   ├── GraphAlgorithms.cs                     ← Kahn + DFS three-colour
│   │   ├── SchedulerEngine.cs                     ← composite priority dispatching
│   │   ├── ScoreWeights.cs                        ← AHP weights, normalized
│   │   ├── RecommendationResult.cs
│   │   └── Statistics/
│   │       ├── OnlineStatistics.cs                ← Welford running mean/M2
│   │       ├── NormalDistribution.cs              ← Phi(z) via Abramowitz-Stegun
│   │       └── LogNormalRisk.cs                   ← P(actual > threshold)
│   ├── App/
│   │   ├── Validation.cs                          ← InputValidator (server-side)
│   │   └── SampleDataSeeder.cs                    ← demo data on first run
│   ├── wwwroot/
│   │   └── index.html                             ← single-file UI (HTML/CSS/JS)
│   └── docs/
│       ├── ALGORITHMS.md                          ← deep mathematical reference
│       └── AI_HANDOFF.md                          ← this file
└── try.Tests/                                     ← xUnit, .NET 10
    ├── try.Tests.csproj
    ├── HeapTests.cs                               ← 3 tests
    ├── GraphAlgorithmsTests.cs                    ← 6 tests
    ├── OnlineStatisticsTests.cs                   ← 4 tests
    ├── NormalDistributionTests.cs                 ← 4 tests
    ├── LogNormalRiskTests.cs                      ← 6 tests
    └── SchedulerEngineTests.cs                    ← 6+ tests
                                                   total: 35 tests, all green
```

---

## 5. Data model

### 5.1 Domain records (`Domain/TaskModels.cs`)

```csharp
TaskInput(Title, TaskType, EstimatedDurationMinutes, DeadlineUtc,
          Urgency, Importance, LastWorkedOnUtc?)

TaskItem(Id, Title, TaskType, EstimatedDurationMinutes,
         AdjustedDurationMinutes, DeadlineUtc, Urgency, Importance,
         CreatedUtc, LastWorkedOnUtc?, IsCompleted)

Dependency(TaskId, DependsOnTaskId)
   meaning: TaskId depends on DependsOnTaskId, i.e.,
   DependsOnTaskId must complete before TaskId can start.

TaskTypeStat(TaskType, EwmaMinutes, RawMeanMinutes,
             RawM2Minutes, SampleCount)

SchedulerSnapshot(Tasks, Dependencies, TaskTypeStats)
```

### 5.2 SQLite schema

Three tables:

```sql
Tasks(
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  Title, TaskType, EstimatedDurationMinutes,
  AdjustedDurationMinutes, DeadlineUtc, Urgency,
  Importance, CreatedUtc, LastWorkedOnUtc, IsCompleted)

Dependencies(
  TaskId, DependsOnTaskId,
  PRIMARY KEY (TaskId, DependsOnTaskId),
  FK CASCADE on both sides,
  CHECK (TaskId <> DependsOnTaskId))

TaskTypeStats(
  TaskType TEXT PRIMARY KEY,
  EwmaMinutes REAL NOT NULL,
  SampleCount INTEGER NOT NULL,
  RawMeanMinutes REAL NOT NULL DEFAULT 0.0,    -- added by idempotent migration
  RawM2Minutes REAL NOT NULL DEFAULT 0.0)      -- added by idempotent migration
```

WAL mode + foreign keys enabled per connection. The two `Raw...`
columns are added by `EnsureColumn` on startup if the existing DB does
not have them yet — this is a defensive idempotent migration so that
old DBs upgrade in place.

---

## 6. The algorithm stack

For each component: what it does, citation, complexity. For the deep
mathematical specification with derivations, see
`docs/ALGORITHMS.md`.

### 6.1 BinaryMaxHeap (`core_engine/BinaryMaxHeap.cs`)
- Array-backed binary heap, comparer-parameterized.
- Push `O(log n)`, Pop `O(log n)`. Build via n pushes is `O(n log n)`.
- Cormen et al. ch. 6.

### 6.2 GraphAlgorithms (`core_engine/GraphAlgorithms.cs`)

`KahnAvailable(ids, deps)` — returns the in-degree-zero subset (the
ready frontier). `O(V + E)` time, `O(V)` space. Kahn 1962.

`HasCycle(ids, deps)` — three-colour DFS. White / gray / black.
A back-edge (gray neighbour) proves a cycle. `O(V + E)`. Cormen ch. 22.

`OutgoingCounts(ids, deps)` — per-vertex out-degree map. `O(V + E)`.

### 6.3 The composite priority score (`core_engine/SchedulerEngine.ComputeScore`)

Linear combination of six named sub-rules with AHP-derived weights:

```
score(j) = α · UrgencyRule(j)
         + β · ImportanceRule(j)
         + γ · ComposedRisk( GraphCriticalityRule(j), DueRiskRule(j) )
         + δ · AgingRule(j)
         + ε · ApparentTardinessCostRule(j)
```

Weights `(α, β, γ, δ, ε) = (0.27, 0.23, 0.20, 0.15, 0.15)` from Saaty's
AHP pairwise-comparison method, normalized to sum to 1.

Sub-rules (each is a private static method in `SchedulerEngine.cs`):

- `UrgencyRule(task)` → `clamp(urgency/10, 0, 1)`. Source: user input.
- `ImportanceRule(task)` → `clamp(importance/10, 0, 1)`. Saaty 1990.
- `GraphCriticalityRule(out, total)` → `out / (total - 1)`. Pinedo 2016.
- `DueRiskRule(criticalRatio, timeRemaining, typeStat)` → probabilistic
  if `typeStat.SampleCount ≥ 2 && RawMean > 0 && M2 > 0`, else falls
  back to `1 − criticalRatio` (Goodman 1965). See § 7 below.
- `ComposedRisk(graph, due)` → `clamp(0.65·graph + 0.35·due, 0, 1)`.
- `AgingRule(daysStalled)` → `clamp(daysStalled / 7, 0, 1)`.
  Silberschatz et al. 2018 ch. 6.
- `ApparentTardinessCostRule(criticalRatio)` → `clamp((1/cr)/4, 0, 1)`.
  Vepsalainen-Morton 1987.

Tie-break order on equal scores: earliest deadline → higher importance
→ lower id (deterministic).

### 6.4 EDF schedulability test (`SchedulerEngine.IsHighPressure`)

Sorts ready tasks by deadline, accumulates needed hours, fires `true`
the moment cumulative work exceeds remaining time. Optimal feasibility
test for non-preemptive single-machine scheduling (Liu-Layland 1973).
`O(n log n)`.

### 6.5 EWMA duration learning (`Data/TaskRepository.RecordActualDuration`)

```
EWMA_k = α · actual_k + (1 - α) · EWMA_{k-1}
```

with `α = 0.40` (within the literature's [0.1, 0.5] range; tuned for
fast adaptation while damping single-sample noise — Hyndman-Athanasopoulos
ch. 7, NIST handbook §6.4.3.1, Holt 1957).

The EWMA mean drives `AdjustedDurationMinutes` for all pending tasks of
that type, syncing on every actual-duration recording.

---

## 7. The probabilistic risk system (the centerpiece)

This is the part that turned the project from "weighted sort" into a
real composite heuristic with substantive statistics content. Read
this section twice if you have to.

### 7.1 The components

```
Welford  →  (RawMean, RawM2, SampleCount)  ──┐
                                              │  feeds
EWMA     →  EwmaMinutes  ────────────────────┤
                                              ▼
                              LogNormalRisk.ProbabilityExceeds(
                                  mean = RawMean,
                                  variance = RawM2 / (n - 1),
                                  threshold = timeRemainingMinutes)
                                              │
                                              ▼ uses
                              NormalDistribution.Cdf(z)  via
                              Abramowitz-Stegun §26.2.17
                                              │
                                              ▼
                              dueRisk = P(actual > timeRemaining)
                                              │
                                              ▼
                              ComposedRisk(graphRisk, dueRisk)
                                              │
                                              ▼
                              score (composite priority)
```

### 7.2 OnlineStatistics — Welford's algorithm

`core_engine/Statistics/OnlineStatistics.cs`. Numerically stable running
mean and sample variance. `Update(x)` is `O(1)`. Persisted to disk in
`TaskTypeStats(RawMeanMinutes, RawM2Minutes, SampleCount)` and
rehydrated on every update via the constructor that takes
`(sampleCount, mean, m2)`. Welford 1962, Knuth TAOCP §4.2.2.

### 7.3 NormalDistribution — Φ(z) via Abramowitz-Stegun

`core_engine/Statistics/NormalDistribution.cs`. The standard-normal CDF
is implemented as a closed-form polynomial (`§26.2.17`) with documented
worst-case error 7.5×10⁻⁸. **Hand-rolled — no library call** (Req. 8/10).

For `z ≥ 0`:
```
k = 1 / (1 + 0.2316419 |z|)
poly = k · (b1 + k · (b2 + k · (b3 + k · (b4 + k · b5))))
Φ(z) = 1 − φ(z) · poly
```
For `z < 0`: `Φ(z) = 1 − Φ(−z)` by symmetry.

### 7.4 LogNormalRisk — P(actual > threshold)

`core_engine/Statistics/LogNormalRisk.cs`. Given the arithmetic
`(mean, variance)` of observed durations, fits a log-normal via
moment-matching:
```
σ² = ln(1 + variance / mean²)
μ  = ln(mean) − σ²/2
P(X > t) = 1 − Φ((ln t − μ) / σ)
```

Edge cases handled:
- `mean ≤ 0` ⇒ 0 (no valid log-normal location)
- `variance ≤ 0` ⇒ degenerate step at `mean`
- `threshold ≤ 0` ⇒ 1 (positive draw always exceeds 0)

### 7.5 Why log-normal

Task durations are non-negative and right-skewed (occasional big
overruns). The log-normal is the standard model in queueing and
software-effort literature for time-to-finish data
(Limpert-Stahel-Abbt 2001).

### 7.6 Fallback regime

When a task type has fewer than two observed completions, sample variance
is undefined. `DueRiskRule` detects this (`typeStat is { SampleCount: >= 2,
RawMeanMinutes: > 0, RawM2Minutes: > 0 }`) and falls back to the
Goodman-1965 Critical-Ratio heuristic. This is intentional and documented:
the engine is honest about when it has enough data and when it doesn't.

---

## 8. API surface (`Program.cs`)

ASP.NET Core minimal API. Endpoints:

| Verb | Path | Body | Response |
| --- | --- | --- | --- |
| GET | `/` | — | static `wwwroot/index.html` |
| GET | `/api/recommendation` | — | `RecommendationResult` |
| GET | `/api/tasks` | — | `IReadOnlyList<TaskItem>` |
| POST | `/api/tasks` | `TaskInputDto` | `{ id }` |
| POST | `/api/tasks/{id}/complete` | `CompleteTaskDto?` (optional `actualDurationMinutes`) | 200 OK |
| POST | `/api/tasks/{id}/dependency` | `AddDependencyDto` | 200 OK or 400 (cycle / missing target) |
| DELETE | `/api/tasks/{id}` | — | 200 / 404 |
| PATCH | `/api/tasks/{id}` | `UpdateTaskDto` | 200 OK |

Validation errors return `{ message: string }` with HTTP 400.

`RecommendationResult` shape today (Step 1 has not landed yet — see § 13):
```
{
  recommendedTask: TaskItem | null,
  score: number,
  explanation: string,
  highPressure: bool,
  availableTasks: [{ task: TaskItem, score: number }, ...]
}
```

---

## 9. Frontend (`wwwroot/index.html`)

Single-file static page. Vanilla JS, no build step. Renders three views:
hero card (recommended task), upcoming list, weekly horizon. Calls
`/api/recommendation` and `/api/tasks` on load and after every mutation.

The frontend is a **thin renderer** — it does not implement the
algorithm. There is intentionally no client-side scoring, no
hardcoded sample data, no fallback "preview" mode. (An earlier version
violated this and was reverted; do not reintroduce client-side
algorithm logic.)

---

## 10. Test suite (`try.Tests/`)

35 tests, all green. xUnit, .NET 10. Tests cover:

- `BinaryMaxHeap` push-pop ordering, empty-pop, count tracking.
- `GraphAlgorithms` Kahn ready-set on linear / diamond / no-edges;
  cycle detection on cyclic and acyclic graphs; outgoing-counts.
- `OnlineStatistics` running variance vs offline `Σ(x − x̄)² / (n − 1)`;
  one-sample edge case; persistence rehydration; hand-computed
  `(50, 70) → (mean=60, M2=200)`.
- `NormalDistribution.Cdf` against six standard-table reference values
  to 5-decimal precision; symmetry over 30 points; ±∞ boundary.
- `LogNormalRisk.ProbabilityExceeds` hand-computed
  `P(actual > 50 | LogN(60, 200)) ≈ 0.748`; behaviour at the mean;
  far-tail vanishing; degenerate edge cases.
- `SchedulerEngine.Recommend` empty snapshot; higher-urgency wins;
  precedence respected; probabilistic path engages with sufficient
  samples; heuristic fallback engages without; **probabilistic strictly
  dominates heuristic** on the same task with same input;
  **deterministic across calls** (the §7 parenthetical regression test).

---

## 11. Build and run

```bash
# build everything (web project + tests)
dotnet build "C:/Users/yahav/C#_projects/c#_projects.sln"

# run the web server (http://localhost:5000)
cd "C:/Users/yahav/C#_projects/try"
dotnet run --no-build

# run tests
cd "C:/Users/yahav/C#_projects/try.Tests"
dotnet test --nologo
```

`schedulerpro.db` is created on first run with seed data
(see `App/SampleDataSeeder.cs`). Delete it to reset.

---

## 12. Development conventions and constraints

**Things you must NOT do:**

1. Do not add a Genetic Algorithm, Simulated Annealing, or any other
   metaheuristic. The composite-heuristic framing is the entire
   defense story (§ 3); a metaheuristic would invalidate it.
2. Do not introduce any randomness in the decision path. No `Random`,
   no `Guid.NewGuid()` for ranking, no sampling. The
   `Recommend_DeterministicAcrossCalls` regression test will catch
   this anyway.
3. Do not use Monte Carlo, Minimax, or Alpha-Beta pruning (Req. 13).
4. Do not introduce external libraries that implement the algorithms
   themselves (heap, graph, statistics, distributions). The hand-rolled
   implementations are required for Req. 8 and Req. 10.
   `Microsoft.Data.Sqlite` for I/O is fine; `MathNet.Numerics` would
   not be.
5. Do not move logic into the frontend. The earlier "Quant Desk"
   redesign duplicated the engine in JavaScript and was reverted.
   The frontend is a thin renderer of `/api/recommendation`.
6. Do not change the AHP weights or the EWMA `α=0.4` casually — every
   value is cited and any change must come with a research-backed
   replacement justification (Req. 11).

**Style conventions:**

- C#: file-scoped types, primary constructors where natural, records
  for value types, `sealed` on classes that are not designed for
  inheritance.
- Comments: minimal. Only when the *why* is non-obvious. Do not write
  multi-paragraph docstrings.
- No emojis anywhere in code or output unless the user explicitly asks.
- The frontend is hand-written vanilla JS in a single HTML file.
  Do not introduce a build step (no React, no bundler).

**Process conventions (from collaboration with the user):**

- The user has limited time per session. Plan small, well-scoped
  changes; report after each milestone.
- Before any significant change, give a short plan + rationale and
  wait for confirmation. The user has rejected aggressive refactors
  in the past.
- After every milestone, give a structured short report covering:
  what was done, files touched, how it was verified, what changed
  visibly.

---

## 13. Current state and pending work

### 13.1 What is done (Milestones A–D)

- **A. Refactor**: `SchedulerEngine.ComputeScore` decomposed into named
  sub-rules `UrgencyRule`, `ImportanceRule`, `GraphCriticalityRule`,
  `DueRiskRule`, `AgingRule`, `ApparentTardinessCostRule`,
  `ComposedRisk`. Behaviour-preserving.
- **B. Statistical primitives added**: `OnlineStatistics.cs`,
  `NormalDistribution.cs`, `LogNormalRisk.cs`. All hand-rolled,
  hand-verified against reference values.
- **C. Probabilistic dueRisk wired in**: schema migrated idempotently;
  `RecordActualDuration` runs Welford alongside EWMA;
  `LoadSnapshot` returns task-type stats; `DueRiskRule` consults the
  log-normal distribution when `n ≥ 2` and falls back to Goodman 1965
  when not.
- **D. Test project added**: 35 tests, green; wired to the solution.

The engine currently computes `P(miss deadline)` for every task and
uses it inside the score, but **does not expose it on the API
response**. This is the single most important pending gap.

### 13.2 Step 1 (next) — expose `P(miss)` to the UI

Goal: the value the engine already computes should be visible in the
API response and rendered in the UI. Plan:

1. Add a `ScoreBreakdown` record (urgN, impN, graphRisk, dueRisk,
   procrast, criticalUrgency, totalScore, criticalRatio,
   `MissDeadlineProbability`, `IsLearnedDistribution`).
2. Add a `Breakdown` field to `ScoredTaskItem` and
   `RecommendationResult.HeroBreakdown`.
3. Populate it in `SchedulerEngine.Recommend` (the values are already
   computed internally — this is plumbing, not algorithm work).
4. Render in `wwwroot/index.html`:
   - On the hero: a one-liner like
     `Risk: 75% chance of overrunning · learned from 12 Writing tasks`
     (or `not yet calibrated` when `IsLearnedDistribution = false`).
   - On each card: a small probability indicator with green / yellow /
     red colour cue.
5. Add 1–2 assertions in `SchedulerEngineTests` to lock in the new
   field contract.

Estimated effort: 2–3 hours.

### 13.3 Other deferred work (priority-ordered, optional)

| Step | Description | Hours |
| --- | --- | --- |
| 2 | `README.md` at project root + `docs/PROJECT_BOOK.md` (defense narrative + screenshots) | 3–4 |
| 3 | Empirical comparison study: composite vs random vs EDF vs brute-force optimum on small instances | 4–5 |
| 4 | Polish: rename misleading `validate()` cycle check; pick one TaskType vocabulary; route `SampleDataSeeder` through `InputValidator`; add Big-O XML comments; split `Program.cs` endpoints; add `.gitignore` | 2–3 |
| 5 | Optional asm bonus: one MASM x64 routine via `[DllImport]` for the `Phi(z)` polynomial | 2–3 |

---

## 14. Read-first list (in this order)

If you are an AI taking over this project, read these files in order
before proposing or making changes:

1. `docs/AI_HANDOFF.md` — this file.
2. `docs/ALGORITHMS.md` — full mathematical reference.
3. `core_engine/SchedulerEngine.cs` — the composition itself.
4. `core_engine/Statistics/LogNormalRisk.cs` and `NormalDistribution.cs` —
   the probabilistic risk model.
5. `Data/TaskRepository.cs` — schema and persistence.
6. `Domain/TaskModels.cs` — record shapes.
7. `Program.cs` — API surface.
8. `wwwroot/index.html` — frontend (single file).
9. `try.Tests/` — what is expected to be true about the engine.

---

## 15. Outstanding questions for the human

When you start, confirm with the human:

- Whether to start with **Step 1** (expose `P(miss)` in API + UI) or
  with one of the deferred items.
- Whether the ASM bonus (Step 5) is desired.
- Whether a full `PROJECT_BOOK.md` (Step 2) is expected and, if so,
  whether the school provides a template / required structure /
  page count.

Do not assume answers. The user prefers small confirmed steps over
aggressive multi-feature work.

---

## 16. Glossary

| Term | Meaning |
| --- | --- |
| AHP | Analytic Hierarchy Process — pairwise-comparison weight derivation (Saaty 1990) |
| ATC | Apparent Tardiness Cost — composite dispatching rule (Vepsalainen-Morton 1987) |
| CR | Critical Ratio = time-remaining / time-needed |
| EDF | Earliest Deadline First — schedulability test (Liu-Layland 1973) |
| EWMA | Exponentially-Weighted Moving Average (Holt 1957) |
| Welford | Online running mean and variance (Welford 1962) |
| `1 \| prec \| Σwⱼ Tⱼ` | Single-machine weighted tardiness scheduling with precedence (Lawler / Lenstra-Rinnooy Kan-Brucker 1977) — strongly NP-hard |
| Φ(z) | Standard-normal cumulative distribution |
| `P(miss)` | Probability that a task overruns its deadline, computed by `LogNormalRisk.ProbabilityExceeds` |
