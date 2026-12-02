# Tasks: AI Dispatch Load Planner

Ordered work items. Tick `[x]` when done and note deviations. `Dep` lists prerequisite task IDs. `AC` is the acceptance criteria. Refs point at [spec.md](spec.md) (S) and [architecture.md](architecture.md) (A).

Legend: **[T]** needs unit tests, **[UI]** needs on-device or visual check, **[P]** can run in parallel with siblings.

---

## Phase 0: Scaffold

- [x] **T-001 Verify packages and workloads.** Confirm NuGet IDs/versions for SfBottomSheet, SfShimmer, SfLinearGauge, SfDataGrid (+export), SfListView, SfSegmentedControl, SfPopup, SfBusyIndicator, SfEffectsView; confirm available .NET workloads. Record in A section 3. Dep: none. AC: package list pinned in architecture doc; open question 4 resolved. **Note:** Done. Versions pinned in architecture section 3. Corrections: shimmer is in `Syncfusion.Maui.Core` (namespace `Syncfusion.Maui.Shimmer`) and export is `Syncfusion.Maui.DataGridExport`. Plan open question 4 resolved: pinned.
- [x] **T-002 Create solution and app project.** `AIDispatchLoadPlanner.slnx`, `AIDispatchLoadPlanner/` MAUI project mirroring sibling csproj (TFMs, SourceGen with Windows Runtime override, self-contained WinAppSDK). Dep: T-001. AC: project restores; folder layout per A section 2. **Note:** Done with a gap. The MAUI project, platform folders and `.slnx` exist and mirror the sibling samples. The sandbox cannot install the Android or MAUI workloads (the download stalls), so the multi-target project was NOT built for Android, Windows, iOS or Mac Catalyst. Instead all app sources and XAML were compiled in a temporary `net10.0` copy of the project (0 errors, 0 warnings). Build the real targets on a machine with the workloads.
- [x] **T-003 Create test project.** `AIDispatchLoadPlanner.Tests` (net10.0, xUnit) linking pure model/service sources. Dep: T-002. AC: `dotnet test` runs a placeholder test. **Note:** Done (Phase 1 prerequisite). Deviation: the test project links sources from `AIDispatchLoadPlanner/Models` and `/Services`; the MAUI app csproj (T-002) does not exist yet, so those folders hold only pure code for now. Run with `dotnet test` using the net10.0 SDK.
- [x] **T-004 Theme tokens and styles.** Light/dark colour tokens, semantic colours, four vehicle colours, typography, icon font mapping. Dep: T-002. AC: tokens match S 5.1 and 3.2; reconciled with Stitch if accessible. **Note:** Done. Tokens in `Resources/Styles/Colors.xaml` (`{Token}Light`/`{Token}Dark`) and `Styles.xaml`; Material Icons font reused from the sibling samples. Values are the spec 5.1 semantic palette, not Stitch's exact tokens (open question 6).
- [x] **T-005 Seed JSON.** `Resources/Raw/dispatch-seed.json` with routes, 4 vehicles, 20 packages, timing constants exactly per S 3. Dep: T-002. AC: totals 20 / 2,004 lb / 293 cu ft. **Note:** Done. `AIDispatchLoadPlanner/Resources/Raw/dispatch-seed.json`; totals asserted in tests.

## Phase 1: Domain and validation (pure C#)

- [x] **T-010 Models and enums [T].** All entities and enums from S 2, `Result<T>`. Dep: T-003. AC: compile in test project, no MAUI references. **Note:** Done. Times are `TimeSpan`; `TimeFormat` handles 12-hour display/parse.
- [x] **T-011 DispatchDataService [T].** Load seed JSON, input-shape validation (unique IDs, required fields, positive numbers, Express needs deadline). Dep: T-010, T-005. AC: seed-integrity tests: counts, route/type counts, every package has at least one eligible vehicle. **Note:** Done. Also exposes `ValidatePackage` and `ValidateVehicle` for Phase 4 add/edit.
- [x] **T-012 EligibilityValidationService [T] [P].** Rules S 4.2 with ineligibility reasons. Dep: T-010. AC: matrix tests (route, capability, status, oversize); Refrigerated only VH-02; Heavy only VH-03; R1 never to VH-02. **Note:** Done.
- [x] **T-013 CapacityCalculationService [T] [P].** S 4.3. Dep: T-010. AC: boundary tests at 79.9, 80, 90, 90.1, 100, 100.1 percent; future-dispatch excluded; max(weight, volume). **Note:** Done.
- [x] **T-014 TimingCalculationService [T] [P].** S 4.4. Dep: T-010. AC: loading complete, departure readiness, ETAs from depth, service minutes, Express deadline blocking and 15-minute warning, shift end; 12-hour formatting. **Note:** Done. Express 'At Risk' = within 15 min of deadline (arriving exactly at the deadline is At Risk, not Late).
- [x] **T-015 PlanValidationService [T].** Build `VehicleLoadPlan`s, alerts, `Recalculate(affected)`, plan state machine, `CanApprove`, final approval validation. Dep: T-012, T-013, T-014. AC: tests for each blocking rule, unassigned, future-dispatch reason, state transitions, scenarios S 3.5 reproduce (capacity blocker on VH-04, Express timing blocker on R2 reorder, VH-04 departure readiness). **Note:** Done. Unknown vehicle ids and missing packages become Unassigned; stop sequences are renumbered 1..n.
- [x] **T-016 DispatchSessionService [T].** In-memory state, pinned changes, apply reassign/reorder/defer, approval with `ApprovalId` duplicate prevention, `Reset()`. Dep: T-015. AC: tests: pinned survives regeneration; duplicate approve ignored; reset restores seed. **Note:** Done. Adds `MoveStop`, `Defer`, `Reassign`, `Approve(Guid)`; `ApplySuggestion` merges pinned changes over AI results.

## Phase 2: AI planning

- [x] **T-020 AiConfigurationService.** SecureStorage-backed endpoint/key/deployment, `IsConfigured`, dev env-var import, HTTPS enforcement. Dep: T-002. AC: no secrets in repo; missing config reported without exceptions. **Note:** Done. Storage sits behind `ISecretStore`; the MAUI `SecureStorage` adapter is added with the app project (T-002/T-030). Env import takes a reader function so only desktop passes one.
- [x] **T-021 Request builder [T].** Build the constrained request (A 6.1) from session data with allowed vehicles and pinned items; sanitise notes. Dep: T-012, T-016. AC: tests prove each package carries only eligible vehicles; ineligible never appear. **Note:** Done. Packages with no eligible vehicle are withheld from AI (`Unplaceable`) and stay Unassigned; deferred packages are sent as `deferred`, not as packages.
- [x] **T-022 SuggestedPlanValidator [T].** All rejection reasons A 6.3. Dep: T-015. AC: one test per reason (malformed JSON, missing, duplicate, unknown ID, ineligible vehicle, non-contiguous sequence, pinned changed, overlong text); valid response yields assignments. **Note:** Done. Pinned check requires the same vehicle and stop sequence. Alternatives are filtered, not trusted. Code fences around JSON are tolerated.
- [x] **T-023 DispatchPlanningService and chat client.** `IChatCompletionClient`, Azure OpenAI implementation, 30 s timeout, cancellation, failure kinds A 6.4; initial and alternative generation; explain considerations. Dep: T-020, T-021, T-022. AC: with a fake client, success, each failure kind and invalid response return the correct `Result`; no mutation on failure. **Note:** Done. Endpoint is the base URL and requests go to `{endpoint}/chat/completions` with an `api-key` header, matching the sibling samples. `GenerateAsync` never mutates the session; the caller applies the result through `DispatchSessionService.ApplySuggestion`.
- [x] **T-024 Fake/offline client for tests and demo guard.** Canned valid and invalid responses. Dep: T-023. AC: used by ViewModel tests only; the app never shows fabricated output when AI is unavailable. **Note:** Done. `FakeChatCompletionClient` is in the test project only; a test fails if any app source references it.

## Phase 3: Shared UI foundation

- [x] **T-030 App shell, DI and navigation [UI].** `MauiProgram` registrations, Syncfusion registration, `NavigationService` with gating (page 2 needs validated plan, page 3 approved), step indicator header. Dep: T-016, T-004. AC: gating verified by test; header shows current step. **Note:** Done. `NavigationService` (pure, tested) gates pages; `AppHostPage` shows the step indicator, the context line and loads the seed through `ISeedSource`. Pages 1-3 are placeholders until Phases 4-6. Fixed demo planning date: Mon, Mar 2, 2026 (open question 5).
- [x] **T-031 Layout switching.** Width converters and `IsDesktopLayout` (900 dp). Dep: T-030. AC: pages swap templates on resize without losing state. **Note:** Done. `LayoutService` (pure, tested) with the 900 dp breakpoint; the page forwards its width. ViewModels are shared so a resize keeps state.
- [x] **T-032 ModalService and hosts [UI].** One `SfPopup` centered dialog host and one `SfBottomSheet` host (grabber, scroll body, sticky footer), result passing. Dep: T-031. AC: sample content opens as dialog on desktop and sheet on mobile from the same ViewModel. **Note:** Done. `ModalService` (pure, tested) plus `ModalSurface`, one `SfPopup` and one `SfBottomSheet` in `AppHostPage`. Only the active container builds the body, so one ViewModel is never bound to two views. Preview content: `ModalPreviewViewModel`/`ModalPreviewView` (to be replaced by real supporting screens). Not run on a device.
- [x] **T-033 Shared components.** Type badge (icon + text), capacity state chip, alert row, vehicle chip, empty/error state view, loading overlay (`SfBusyIndicator`), shimmer placeholders (`SfShimmer`). Dep: T-004. AC: every state shows text + icon + colour in light and dark. **Note:** Done. `StateChip`, `TypeBadge`, `CapacityStateChip`, `VehicleChip`, `AlertRow`, `StateMessageView`, `LoadingOverlay` (SfBusyIndicator) and `ShimmerPlaceholder` (SfShimmer). `StatePresentation` (pure, tested) guarantees text + icon + colour for every state. The intake placeholder shows all of them. Not checked visually in light and dark.

## Phase 4: Page 1 Package Intake

- [ ] **T-040 PackageIntakeViewModel [T].** Collections, route/type/search filters, active tab, totals, generate/retry commands, state flags. Dep: T-016, T-023. AC: ViewModel tests: filters, empty and no-result flags, generate success navigates, failure/invalid keep data and set error with Retry, no assignments created pre-generate.
- [ ] **T-041 Intake desktop view [UI].** Two `SfListView` lists, route `SfSegmentedControl`, footer summary and Generate action per S 5.3. Dep: T-040, T-033. AC: layout matches design; no assignment data shown.
- [ ] **T-042 Intake mobile view [UI].** Packages/Vehicles `SfSegmentedControl` states, compact lists, route inside rows, sticky Generate, FAB/header add. Dep: T-040, T-033. AC: no horizontal scroll; sticky action always visible.
- [ ] **T-043 Package Details / Add Package [T] [UI].** Read-only, inline edit, inline delete confirmation, add form with validation; dialog and sheet. Dep: T-032, T-011. AC: validation messages; delete confirmation inline; changes persist in session; "No eligible vehicle" flag updates.
- [ ] **T-044 Vehicle Details / Add Vehicle [T] [UI].** Same pattern for vehicles; deleting a vehicle re-evaluates package eligibility. Dep: T-032, T-011. AC: as T-043.
- [ ] **T-045 Generate flow states [UI].** Busy overlay, missing-credentials banner and Configure dialog, failure with Retry, invalid-response message. Dep: T-040, T-020. AC: each state reachable and demonstrable; no fabricated output; Page 2 opens only after validated plan.

## Phase 5: Page 2 Dispatch Plan Review

- [ ] **T-050 DispatchPlanReviewViewModel and VehiclePanelViewModel [T].** Panels, selection, alerts, attention list, future-dispatch list, commands. Dep: T-016, T-040. AC: tests: reassign limited to eligible; reorder recalculates ETAs and alerts; defer needs reason; blocking prevents approval; alternative plan never overwrites pinned.
- [ ] **T-051 Desktop four-panel view [UI].** Per S 5.4: header (state badge, counts, Alt plan, Approve), panels with `SfLinearGauge` (weight, volume), schedule, capability chips, alerts, route assessment, adjustments, considerations expander, shipments `SfListView` with row actions. Dep: T-050, T-033. AC: all four vehicles visible; state text/icon/colour on gauges.
- [ ] **T-052 Mobile review view [UI].** 2 x 2 vehicle selector, hero, snapshot, alerts, collapsible details, compact shipment rows, Reorder Stops mode, Shipments Needing Attention, sticky approve. Dep: T-050, T-033. AC: no horizontal card scroll; reorder has up/down buttons for accessibility.
- [ ] **T-053 Shipment Details and Planning Considerations [UI].** Dialog/sheet content per S 5.6; AI text labelled; C# facts always present. Dep: T-032, T-050. AC: reusable read-only mode flag for Page 3.
- [ ] **T-054 Assign to Another Vehicle [T] [UI].** Eligible alternatives with capacity-after-move, route, capability, timing impact. Dep: T-032, T-050. AC: ineligible vehicles absent; confirm applies and pins; both vehicles recalculated.
- [ ] **T-055 Future dispatch.** Mark for future dispatch with required reason; future list; undo. Dep: T-050. AC: empty reason rejected; shipment leaves capacity and stop order.
- [ ] **T-056 Generate Alternative Plan [UI].** Call service with pinned constraints, preview diff, Apply/Discard, failure preserves current plan. Dep: T-023, T-050. AC: pinned items unchanged after apply; invalid response discarded.
- [ ] **T-057 Approve Dispatch Plan dialog/sheet [T] [UI].** Final review, warning acknowledgement, final C# validation, duplicate prevention, success navigates to Page 3. Dep: T-050, T-032. AC: Approve disabled while blockers or unresolved exist; double-tap approves once.

## Phase 6: Page 3 Approved Dispatch Plan

- [ ] **T-060 SfDataGrid spike.** Verify grouping, sticky headers, filter row, search, expand/collapse, selection, export on Android and Windows; mobile no-horizontal-scroll with 56 px rows. Dep: T-002. AC: findings recorded in plan.md Open Questions / notes.
- [ ] **T-061 ApprovedDispatchPlanViewModel [T].** Manifest rows with type badge and group key, search/filter state, execution summary, export/print/new-plan commands. Dep: T-016. AC: tests: every shipment has a type (including Standard); future-dispatch group present when applicable; new plan resets session.
- [ ] **T-062 Desktop manifest view [UI].** SfDataGrid primary element, grouping by Assigned Vehicle with coloured group headers, columns S 5.5, route and execution summary line, actions. Dep: T-061, T-060. AC: read-only; groups expand/collapse; search, sort, inline filter, selection work.
- [ ] **T-063 Mobile manifest view [UI].** Three columns (Shipment, Destination, Status), grouped by vehicle, no Vehicle column, one type badge per row, row height at least 56 px, no horizontal scroll, row tap opens read-only Shipment Details sheet. Dep: T-061, T-053. AC: as listed.
- [ ] **T-064 ManifestExportService [UI].** Export (XLSX, honouring grouping), Print (PDF + platform print/share), success/failure messages. Dep: T-061. AC: works on Android and Windows; failure leaves page unchanged.
- [ ] **T-065 Create New Plan.** Confirmation, `Reset()`, navigate to Page 1 with seed restored. Dep: T-016, T-061. AC: no stale plan or filters; Page 1 fully usable.

## Phase 7: Hardening

- [ ] **T-070 Accessibility pass [UI].** SemanticProperties, focus order, keyboard use on desktop, contrast, 44 px targets, font scaling. Dep: Phases 4-6.
- [ ] **T-071 Theme pass [UI].** Verify light and dark across all pages and dialogs/sheets. Dep: Phases 4-6.
- [ ] **T-072 Error-path pass [UI].** Walk missing credentials, timeout, HTTP error, invalid response, export failure; confirm data/plan preserved and no fabricated output. Dep: Phases 4-6.
- [ ] **T-073 Platform builds.** Build Android and Windows; build-check iOS and macOS where tooling is available; record results. Dep: Phases 4-6.
- [ ] **T-074 Code-behind audit.** Ensure no business logic in code-behind; grep for service use in `*.xaml.cs`. Dep: Phases 4-6. AC: only view plumbing remains.
- [ ] **T-075 Stitch reconciliation.** Compare finished UI to Stitch using checklist S 5.9; log and fix differences. Dep: Phases 4-6. AC: checklist ticked or deviations recorded.

## Phase 8: Release

- [ ] **T-080 README.** Setup, AI configuration, assumptions, controls, supported platforms, build steps, validation ownership, session lifecycle, scope exclusions, explainer, screenshots/GIF. Dep: Phase 7. AC: meets S 11.
- [ ] **T-081 Repo index.** Add the sample to the repository README. Dep: T-080.
- [ ] **T-082 Security review.** No secrets or keys in history or files; SecureStorage use; prompt-injection handling; logging review; HTTPS enforcement. Dep: Phase 7.
- [ ] **T-083 Final acceptance.** Walk the full checklist S 12 on Android and Windows; update this file. Dep: all.
