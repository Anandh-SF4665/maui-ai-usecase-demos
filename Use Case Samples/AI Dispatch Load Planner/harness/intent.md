# Intent: AI Dispatch Load Planner

## One-line intent

Show, with a realistic logistics scenario, how a .NET MAUI app can use AI to **suggest** a dispatch plan while deterministic C# **validates** every option and the human dispatcher keeps **final control**.

> **C# validates. AI suggests. The dispatcher decides.**

## Why this sample exists

Most AI samples are chat-first. Logistics is a domain where a wrong suggestion has a real cost (overloaded truck, frozen goods in a dry van, a late Express delivery). This sample demonstrates the pattern that makes AI usable in such domains:

1. C# computes the set of allowed choices.
2. AI picks among only those choices and explains why.
3. C# re-validates the answer and rejects anything outside the allowed set.
4. The dispatcher reviews, edits and approves.

It also doubles as a showcase for Syncfusion .NET MAUI controls (SfDataGrid above all) in a complete, responsive, cross-platform MVVM workflow, suitable for GitHub and showcase.syncfusion.com.

## Audience

| Audience | What they should take away |
|---|---|
| Developers evaluating Syncfusion .NET MAUI | Real use of SfDataGrid, SfListView, SfSegmentedControl, SfLinearGauge, SfPopup, SfBottomSheet in one coherent app; desktop dialogs vs mobile bottom sheets from one ViewModel set |
| Product teams exploring logistics apps | A credible plan, review, approve, manifest workflow |
| Dispatch coordinators and logistics managers | A believable tool that reduces manual planning and never takes control away |
| Warehouse and transport supervisors; small and medium US delivery operations | Capacity, timing, handling and route issues are surfaced before approval |

## Principles (these settle disagreements)

1. **Human control.** AI never applies a change, overrides a dispatcher decision, or approves. Approval needs final C# validation and an explicit dispatcher action.
2. **C# is authoritative.** Eligibility, capacity, timing, readiness, alerts and plan state are computed in C#. AI text is explanation only.
3. **Constrained AI.** AI receives only C#-approved vehicle choices per package. Any response outside them is invalid and rejected.
4. **No fabrication.** If AI fails or is invalid, show the failure with Retry and keep the current data. Never show invented plan output.
5. **No silent overwrite.** Dispatcher changes are pinned and survive regeneration and alternative plans.
6. **Failures preserve work.** Service failure never loses local data or the current plan.
7. **Focused UI.** Task-first pages: input, vehicle-first review, grid-centred manifest. No dashboards, KPI tiles, maps, large charts, chatbot panels or decorative effects.
8. **One ViewModel set, two presentations.** Desktop dialogs and mobile bottom sheets share ViewModels.
9. **Accessible by default.** State = text + icon + colour; light and dark themes.
10. **Showcase-ready.** Self-contained: local data, in-memory session, no backend, clear README.

## Success criteria

- A first-time viewer completes Intake, Generate, Review, Modify, Approve, Manifest, Export, New Plan in under five minutes on Android and Windows.
- The invalid-AI-response, missing-credential, and service-failure paths are demonstrable and never show fabricated output.
- At least one seeded scenario forces a blocking issue that the dispatcher resolves by reassigning, reordering, or deferring a shipment.
- The approved manifest is a read-only SfDataGrid that groups, searches, filters, sorts, exports and prints.
- Validation services are unit-tested; the README documents validation ownership.

## Non-goals

Live maps, traffic, GPS, navigation, tracking, driver management, package scanning, physical loading simulation, authentication, backend services, automatic approval, production fleet execution.
