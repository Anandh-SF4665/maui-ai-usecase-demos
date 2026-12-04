# AGENTS.md: AI Dispatch Load Planner

Instructions for any AI coding agent working in this sample. Read this file first, then the harness documents in the order below.

> **C# validates. AI suggests. The dispatcher decides.**

## Read order

1. [harness/intent.md](harness/intent.md): why the sample exists and the principles that settle disputes.
2. [harness/spec.md](harness/spec.md): the source of truth for behaviour, UI, data, rules and states.
3. [harness/architecture.md](harness/architecture.md): project layout, MVVM, services, AI contract, DI.
4. [harness/plan.md](harness/plan.md): phases, milestones, risks, definition of done.
5. [harness/tasks.md](harness/tasks.md): the ordered, checkable work items. Pick the next unchecked task whose dependencies are done.

If documents disagree, precedence is: **intent > spec > architecture > plan > tasks**. Fix the lower document, or raise the conflict to the user. Never silently pick one.

## Working rules

- Work one task at a time from `harness/tasks.md`. Tick the box and note deviations when done. Do not start work that is not in the task list without adding a task first.
- Match the repo's existing samples (see `Use Case Samples/Smart Vehicle Care`, `Travel Planner`): `net10.0` MAUI, `UseMaui`, `Nullable` enabled, `ImplicitUsings` enabled, `.slnx` solution, Syncfusion packages, Windows `MauiXamlInflator=Runtime` workaround.
- Sample root layout: `AI Dispatch Load Planner/AIDispatchLoadPlanner.slnx`, project folder `AIDispatchLoadPlanner/`, `README.md`, and `harness/`.
- MVVM only. **No business logic in code-behind.** Code-behind may only do view plumbing (e.g. wiring a control event to a command when no bindable alternative exists).
- ViewModels are shared between desktop and mobile layouts. Layout switching is a view concern.
- All operational numbers (utilization, ETA, loading completion, readiness, alerts) are computed in C#. Never take a number from AI output.
- AI returns IDs and short text only. It never applies a change, never approves, and never sees an ineligible vehicle for a package.
- Never commit API keys, endpoints with keys, or secrets. Use the credential mechanism in the architecture document. Never log secrets.
- Never display fabricated planning output. If the service fails or returns an invalid response, show the error state with Retry and keep local data and the current plan.
- Accessibility: every state is conveyed by text + icon + colour, never colour alone. Touch targets are at least 44 px; mobile manifest rows are at least 56 px.
- Out of scope (do not add): maps, traffic, GPS, navigation, tracking, driver management, scanning, loading simulation, authentication, backend, auto-approval, dashboards, KPI tiles, chatbot panels, decorative effects.

## Build and verify

- Linux sandbox cannot build MAUI Windows/iOS/macOS targets. Where the Android workload is unavailable, verify the pure C# logic through the unit test project (`AIDispatchLoadPlanner.Tests`, plain `net10.0`, referencing the linked model/service sources) and state clearly what was not built.
- Before marking a task done: build what can be built, run the unit tests, and re-read the acceptance criteria in `harness/tasks.md`.
- Validation services (`EligibilityValidationService`, `CapacityCalculationService`, `TimingCalculationService`, `PlanValidationService`) require unit tests. They are the product's trust boundary.

## Design source

UI design: Stitch project `https://stitch.google.com/projects/6726236637100671217` (requires sign-in; not readable by automation). `harness/spec.md` section 5 transcribes the intended design. If you can read the Stitch project, reconcile it against section 5 and the checklist in section 5.9, and record differences in `harness/plan.md` (Open Questions).

## Definition of done (per task)

Builds (or logic is test-verified when the platform cannot build), acceptance criteria met, no code-behind logic, no secrets, README/harness updated if behaviour changed.
