# Plan: AI Dispatch Load Planner

UI design: Stitch, "Design with AI" (see [spec.md](spec.md) section 5).

> **C# validates. AI suggests. The dispatcher decides.**

## 1. Overview

A cross-platform .NET MAUI showcase that helps dispatchers prepare packages and vehicles, review and modify a suggested dispatch plan, and approve a final read-only manifest. AI uses only C#-approved options and cannot apply changes, override dispatcher decisions, or approve.

Customer value: less manual planning effort; prevents overload and incompatible assignments; explains considerations and alternatives; highlights capacity, timing, route and handling issues; keeps final control with the dispatcher; provides a searchable, grouped, printable, exportable manifest.

## 2. Platform support

| Platform | Level |
|---|---|
| Android | Primary functional validation |
| Windows | Primary functional validation |
| iOS | Build-compatible |
| macOS (Mac Catalyst) | Build-compatible |

Desktop: wide workspaces, centered dialogs. Mobile: task-focused layouts, progressive disclosure, sticky actions, bottom sheets.

## 3. Approach

Build **bottom-up along the trust boundary, then top-down along the flow**:

1. Pure domain and validation first (testable, no UI): this is the product's core claim.
2. AI service with strict validation behind an interface and a fake.
3. Page by page in flow order (Intake, Review, Manifest), desktop and mobile together, so ViewModels stay shared.
4. Cross-cutting polish (themes, accessibility, states), README, release checks.

## 4. Phases and milestones

| Phase | Milestone | Outcome | Exit criteria |
|---|---|---|---|
| 0 | Scaffold | Solution, MAUI project, test project, packages, theme tokens, seed JSON | Builds; seed loads in a test |
| 1 | Domain and validation | Models, eligibility, capacity, timing, plan validation, session | Unit tests green incl. boundary and state-machine cases |
| 2 | AI planning | Request builder, client, response validator, config and credentials, fake client | Validator rejects every invalid case; failure kinds mapped |
| 3 | Shared UI foundation | Styles, converters, width-based layout switching, ModalHost (dialog + sheet), navigation gating | A sample dialog opens as popup on desktop and sheet on mobile |
| 4 | Page 1 Package Intake | Lists, filters, details/add/edit/delete, generate flow with states | Spec 6.1 intake validations pass |
| 5 | Page 2 Dispatch Plan Review | Panels (desktop), selector and hero (mobile), reassign, reorder, defer, alerts, alternative plan, approve | Spec 6.1 review validations pass |
| 6 | Page 3 Approved Dispatch Plan | SfDataGrid manifest desktop and mobile, export, print, new plan | Spec 6.1 manifest validations pass |
| 7 | Hardening | Accessibility, light/dark, error paths, performance, platform builds | Acceptance checklist (spec 12) complete |
| 8 | Release | README, screenshots/GIF, repo README index entry, licensing note | Reviewable PR; showcase-ready |

## 5. Dependencies and sequencing

```
P0 -> P1 -> P2 ----------------------+
        \-> P3 -> P4 -> P5 -> P6 -> P7 -> P8
P2 feeds P4 (generate) and P5 (alternative plan)
```

P1 and P3 may run in parallel after P0. P4 needs P1, P2, P3. P5 needs P4's session wiring. P6 needs P5's approved plan.

## 6. Risks and mitigations

| Risk | Impact | Mitigation |
|---|---|---|
| Stitch design cannot be read by automation | Layout drift from the intended design | Spec section 5 transcribes it; checklist 5.9 and Open Questions below; human review of screenshots against Stitch before Phase 7 |
| Syncfusion control package names or APIs differ from assumed (SfBottomSheet, SfShimmer, DataGrid export) | Rework | Verify with NuGet and Syncfusion docs in T-001 and spike in T-030 and T-060 |
| Android/Windows/iOS/macOS builds not possible in the Linux sandbox | Unverified UI | Keep logic in the pure test project; document what was built; require device validation checklist (architecture 10) |
| SfDataGrid mobile no-horizontal-scroll with 56 px rows and grouping | Layout bugs | Spike early in P6; fixed three-column set with star widths; wrap text |
| AI nondeterminism | Flaky demos | Strict validator, fake client for tests, Retry, clear invalid-response state |
| Prompt injection via notes | Unsafe output | Untrusted-text delimiting, schema-only acceptance, C# re-validation |
| Secrets leaking | Security incident | SecureStorage only, `.gitignore`, no logging of keys, review in T-082 |
| Desktop/mobile divergence | Double maintenance | Shared ViewModels and modal content views; only templates differ |
| Seed scenarios not producing blockers | Weak demo | Seed-integrity tests assert each scenario in spec 3.5 is reachable |

## 7. Definition of done (sample)

- All tasks in [tasks.md](tasks.md) complete; spec acceptance checklist (section 12) ticked.
- Unit tests green; Android and Windows manually walked; iOS and macOS build checked.
- No secrets; README complete per spec 11; scope exclusions respected.
- Harness docs reflect final behaviour.

## 8. Open questions

| # | Question | Needed by | Default if unanswered |
|---|---|---|---|
| 1 | Does the Stitch design differ from spec section 5 (see checklist 5.9)? | Phase 3 | Follow spec section 5 |
| 2 | AI provider: Azure OpenAI only, or also generic OpenAI-compatible? | Phase 2 | OpenAI-compatible client, Azure default |
| 3 | Export format: XLSX only, or XLSX and PDF? Print route per platform | Phase 6 | **Resolved:** XLSX export; PDF used for print. Android and iOS hand the file to the share sheet; Windows opens it in the default viewer so the user can save or print |
| 4 | Pin Syncfusion package versions or `*` like sibling samples? | Phase 0 | Pin to current stable |
| 5 | Show planning date as today or fixed demo date? | Phase 4 | Fixed demo date for reproducible ETAs |
| 6 | Exact Stitch colour tokens and typography | Phase 3 | Spec 5.1 semantic palette |

## Phase 6 spike findings (SfDataGrid)

What was verified by compiling against Syncfusion 35.2.15 (no device was available, so run-time behaviour is **not** verified):

- The grid property names differ from what the docs summary suggested: `AutoGenerateColumnsMode="None"` (not `AutoGenerateColumns`) and `SortingMode="Single"` (not `AllowSorting`). Filtering uses `AllowFiltering` with `FilterRowPosition="FixedTop"`; groups use `GroupColumnDescriptions` and `AllowGroupExpandCollapse`.
- Grouping needs a column to group on, so `AssignedVehicle` is a hidden column (`Visible="False"`) and the group key is a readable string (vehicle, shipment count, capacity state).
- A numeric column with `Format="0;;"` shows nothing for zero, which is used for the Stop column of future-dispatch rows. ETA and deadline are `DateTime?` columns with `Format="h:mm tt"` so they sort by time.
- Template columns (type badge) export through their `MappingName`, so the type text appears in the workbook and PDF.
- Export uses `DataGridExcelExportingController` and `DataGridPdfExportingController` with `CanExportGroups = true`. The desktop grid is always the export source so mobile exports every column; it stays in the page but hidden on mobile.
- The group header is a plain text row. Vehicle colour cannot be applied to it without a custom style, so colour is not shown on group headers; the vehicle name, count and capacity state are.

Still to check on a device (T-060 acceptance): grouping, expand/collapse, sticky headers, the filter row and selection on Android and Windows; that exporting from a hidden grid works; the 56 dp rows and absence of horizontal scrolling on a phone; dark-mode header colours.

## Phase 7 findings (platform builds)

Android was built for real on a Linux machine. These steps worked, and the first two are not obvious:

1. `dotnet workload install maui-android` hung twice at the same pack when it also checked for manifest updates. `dotnet workload install maui-android --skip-manifest-update` finished, in about 25 minutes, because the Android packs are large. Run it detached and do not put a short timeout on it.
2. `dotnet build -t:InstallAndroidDependencies` fails with a null reference when the SDK folder is empty. Install the command-line tools from Google, accept the licenses, then install `platform-tools`, `platforms;android-36` and `build-tools;36.0.0` with `sdkmanager`.
3. A JDK 21 is required (Microsoft Build of OpenJDK works).
4. Then `dotnet build -f net10.0-android -p:AndroidSdkDirectory=<sdk> -p:JavaSdkDirectory=<jdk>` builds in about three minutes with 0 warnings and 0 errors. It writes a signed Debug APK that contains `assets/dispatch-seed.json` and the fonts.

Not possible here: Windows, iOS and Mac Catalyst builds (they need Windows or macOS), and running the app (no emulator or device).

## Lesson from the first device deployment

The first run on Windows and Android crashed at start-up with `XamlParseException: StaticResource not found for key IconLabel` in `AlertRow`. Cause: `App` took `AppHostPage` as a constructor parameter. Dependency injection then built the whole page tree before `App.InitializeComponent()` loaded `Colors.xaml` and `Styles.xaml`, so every `StaticResource` lookup failed. No compile, unit test or static check caught it, because a missing resource is only found when a view loads.

Fix: `App` takes `IServiceProvider` and resolves `AppHostPage` in `CreateWindow`. Two tests now guard the rule: one checks that no `App` constructor parameter is a page, and one checks that every `StaticResource` key in the views is defined. Rule for later work: never resolve a view or page before `Application.InitializeComponent()` has run.

