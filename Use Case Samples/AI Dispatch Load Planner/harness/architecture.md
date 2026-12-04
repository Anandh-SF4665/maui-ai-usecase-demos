# Architecture: AI Dispatch Load Planner

Companion to [spec.md](spec.md). Defines structure, responsibilities, contracts and conventions.

## 1. Principles

- **Trust boundary is C#.** Everything operational is computed by deterministic, unit-tested services. AI sits behind an interface and returns data that is validated before use.
- **MVVM, no code-behind logic.** Views bind to ViewModels. Commands for all actions.
- **Shared ViewModels.** Desktop dialog and mobile bottom sheet host the same content views.
- **Immutable inputs, derived state.** Packages and vehicles are inputs. Assignments are dispatcher/AI decisions. Load plans, alerts, ETAs and plan state are always derived by recalculation, never stored by hand.
- **Failures are values.** Services return result objects (`Result<T>` with error kind), not exceptions, for expected failures.

## 2. Solution layout

```
AI Dispatch Load Planner/
  AIDispatchLoadPlanner.slnx
  README.md
  AGENTS.md
  harness/                      intent, spec, architecture, plan, tasks
  AIDispatchLoadPlanner/        .NET MAUI app (net10.0-android; ios, maccatalyst on non-Linux; windows on Windows)
    MauiProgram.cs  App.xaml  AppShell or single-window host
    Models/                     Package, Vehicle, DeliveryRoute, ShipmentAssignment, VehicleLoadPlan,
                                DispatchPlan, OperationalAlert, DispatchSession, enums, Result
    Services/
      Abstractions/             IDispatchDataService, IDispatchPlanningService (AI), INavigationService, ...
      DispatchDataService.cs
      EligibilityValidationService.cs
      CapacityCalculationService.cs
      TimingCalculationService.cs
      PlanValidationService.cs
      DispatchPlanningService.cs        (AI client + response validation)
      DispatchSessionService.cs
      ManifestExportService.cs          (xlsx/pdf export, print)
      NavigationService.cs
      AiConfigurationService.cs         (credentials via SecureStorage)
    ViewModels/                 PackageIntakeViewModel, DispatchPlanReviewViewModel, ApprovedDispatchPlanViewModel,
                                + item/dialog ViewModels (PackageDetails, AddPackage, VehicleDetails, AddVehicle,
                                ShipmentDetails, AssignVehicle, PlanningConsiderations, ApprovePlan)
    Views/                      PackageIntakePage, DispatchPlanReviewPage, ApprovedDispatchPlanPage
    Views/Shared/               desktop+mobile content views (ShipmentDetailsView, ...), ModalHost (SfPopup / SfBottomSheet)
    Converters/  Behaviors/  Helpers/
    Resources/Raw/dispatch-seed.json
    Resources/Styles/           Colors.xaml (light/dark tokens, vehicle colours), Styles.xaml, Icons
    Platforms/                  Android, iOS, MacCatalyst, Windows
  AIDispatchLoadPlanner.Tests/  plain net10.0 xUnit; links Models and pure services from the app project
```

Pure logic (Models, Eligibility, Capacity, Timing, PlanValidation, response validation, plan state machine) must not reference MAUI types so it compiles in the test project (use `<Compile Include="..\AIDispatchLoadPlanner\Models\**\*.cs" Link="..." />`). MAUI-dependent services (SecureStorage, Share, FileSystem) stay out of the pure set behind interfaces.

## 3. Packages

Pinned in the app csproj: `Microsoft.Maui.Controls` (the SDK's `$(MauiVersion)`), `CommunityToolkit.Mvvm` 8.4.2, `Microsoft.Extensions.Logging.Debug` 10.0.0, and Syncfusion 35.2.15:

| Package | Provides |
|---|---|
| `Syncfusion.Maui.Core` | `ConfigureSyncfusionCore`, SfBusyIndicator, SfEffectsView, SfShimmer (XAML namespace `Syncfusion.Maui.Shimmer`, assembly `Syncfusion.Maui.Core`; there is no separate Shimmer package) |
| `Syncfusion.Maui.Buttons` | SfSegmentedControl, SfButton |
| `Syncfusion.Maui.ListView` | SfListView |
| `Syncfusion.Maui.DataGrid`, `Syncfusion.Maui.DataGridExport` | SfDataGrid and its export |
| `Syncfusion.Maui.Gauges` | SfLinearGauge |
| `Syncfusion.Maui.Popup` | SfPopup |
| `Syncfusion.Maui.BottomSheet` | SfBottomSheet (`IsOpen`, `State`, `StateChanged`) |
| `Syncfusion.Maui.Inputs`, `Syncfusion.Maui.Picker` | form fields |

The Syncfusion license key comes from the `SYNCFUSION_LICENSE_KEY` environment variable (see 7); it is never committed.

## 4. Services and responsibilities

| Service | Responsibility | Pure? |
|---|---|---|
| `DispatchDataService` | Load and validate seed JSON; expose packages, vehicles, routes, timing constants; validate add/edit input shape (IDs unique, required fields, positive numbers) | partly (JSON load via `Stream`) |
| `EligibilityValidationService` | `GetEligibleVehicles(package, vehicles)`; `IsEligible(package, vehicle)`; reasons for ineligibility | yes |
| `CapacityCalculationService` | Weight/volume/utilization and `CapacityState` for a set of assignments; boundary rules in spec 4.3 | yes |
| `TimingCalculationService` | Loading completion, readiness, ETAs per stop, route end, Express deadline and shift-end checks | yes |
| `PlanValidationService` | Orchestrates the three above; builds `VehicleLoadPlan`s and alerts; `Recalculate(plan, affectedVehicleIds)`; plan state machine; `CanApprove`; final approval validation | yes |
| `DispatchPlanningService` | Builds the constrained AI request, calls provider, parses and **validates** the response, returns `Result<SuggestedPlan>`; alternative plan generation; explain considerations | validator is pure; HTTP part is not |
| `DispatchSessionService` | In-memory singleton: packages, vehicles, plan, pinned changes, filters, last error; `Reset()`; raises change notifications | yes |
| `ManifestExportService` | Export manifest (XLSX via grid export, PDF) and print/share; platform specifics behind partials | no |
| `NavigationService` | Gate-aware navigation between the three pages; page 2 requires a validated plan, page 3 an approved plan | no |
| `AiConfigurationService` | Read/write endpoint, key, deployment via `SecureStorage`; `IsConfigured` | no |
| `ModalService` (view helper) | Opens the correct container (SfPopup on desktop, SfBottomSheet on mobile) for a given content ViewModel | no |

Dependency direction: Views to ViewModels to Services to Models. Services never reference ViewModels or Views.

## 5. MVVM structure

### 5.1 Main ViewModels

- `PackageIntakeViewModel`: package and vehicle collections (filtered views), route segment filter, search text, type filter, active tab (mobile), commands (`GeneratePlanCommand`, `RetryCommand`, `OpenPackageCommand`, `AddPackageCommand`, `OpenVehicleCommand`, `AddVehicleCommand`), state flags (`IsLoading`, `IsGenerating`, `HasError`, `ErrorKind`, `IsAiConfigured`), input-total summary.
- `DispatchPlanReviewViewModel`: `VehiclePanels` (four `VehiclePanelViewModel`: load plan, gauge values, alerts, shipments, expanders), `SelectedVehicle` (mobile), `PlanState`, blocking/warning counts, attention list, future-dispatch list, commands (`ReassignCommand`, `MoveStopUpCommand`, `MoveStopDownCommand`, `ToggleReorderModeCommand`, `DeferShipmentCommand`, `GenerateAlternativeCommand`, `OpenApproveCommand`, `ApproveCommand`).
- `ApprovedDispatchPlanViewModel`: read-only manifest rows (`ManifestRow` with type badge and group key), search/filter state, execution summary, commands (`ExportCommand`, `PrintCommand`, `CreateNewPlanCommand`).

### 5.2 Presentation switching

A `WidthToBoolean`-style converter (repo pattern) or `IsDesktopLayout` property driven by window size selects the desktop or mobile template (900 dp breakpoint). ViewModels never branch on platform for logic; they expose the same state to both templates.

### 5.3 Modal content

Each supporting screen is a content view + ViewModel (`PackageDetailsViewModel`, etc.) that is hosted by `ModalService` in either `SfPopup` (desktop, centered) or `SfBottomSheet` (mobile). Results returned through a `TaskCompletionSource<T>` / message so the caller VM does not know the container.

### 5.4 Messaging

Use `WeakReferenceMessenger` sparingly (plan recalculated, session reset). State of record is `DispatchSessionService`.

## 6. AI contract

### 6.1 Request (built by C#)

```json
{
  "task": "initial|alternative",
  "constants": { "dockStart": "7:15 AM", "serviceMinutes": 8 },
  "vehicles": [ { "id": "VH-01", "routes": ["R1"], "departure": "8:00 AM", "maxLb": 320, "maxCuFt": 60, "capabilities": ["FragileHandling"] } ],
  "packages": [ { "id": "PKG-1002", "type": "Express", "route": "R1", "lb": 18, "cuFt": 3, "depth": 22,
                  "deadline": "10:30 AM", "allowedVehicleIds": ["VH-01", "VH-04"], "notes": "<delimited untrusted text>" } ],
  "pinned": [ { "packageId": "PKG-1006", "vehicleId": "VH-04", "stopSequence": 2 } ],
  "avoidPlan": null
}
```

System prompt rules: choose only from `allowedVehicleIds`; return JSON only; never invent IDs; keep text under 160 characters; respect `pinned`; do not compute totals.

### 6.2 Response (strict schema)

```json
{
  "assignments": [ { "packageId": "PKG-1002", "vehicleId": "VH-01", "stopSequence": 2, "consideration": "..." } ],
  "alternatives": [ { "packageId": "PKG-1002", "vehicleIds": ["VH-04"], "reason": "..." } ],
  "summary": "..."
}
```

### 6.3 Validator (`SuggestedPlanValidator`, pure, unit-tested)

Reject (with typed `InvalidReason`) when: not valid JSON or schema; any package missing or duplicated; unknown package or vehicle ID; `vehicleId` not in the package's `allowedVehicleIds`; stop sequences not contiguous from 1 per vehicle; a pinned assignment changed; text over length cap; alternatives containing ineligible vehicles (alternatives are filtered, not trusted). Strings are trimmed and control characters stripped. Valid result is converted into `ShipmentAssignment`s with `Origin = AiSuggested` and handed to `PlanValidationService.BuildPlan`, which computes everything else.

### 6.4 Failure kinds

`MissingCredentials`, `NetworkError`, `Timeout`, `HttpError(status)`, `InvalidResponse(reason)`, `Cancelled`. Each maps to a UI state in spec 9.3. None mutates session data or the current plan.

### 6.5 Provider abstraction

`IChatCompletionClient.CompleteJsonAsync(system, user, ct)` is the only HTTP surface (default `AzureOpenAIChatClient`, `{endpoint}/openai/v1/chat/completions` style used by sibling samples). Tests use a fake client returning canned JSON.

## 7. Credentials and configuration

- No keys in source, JSON seed, or git history. `.gitignore` excludes any local config.
- At runtime: `AiConfigurationService` reads endpoint, API key and deployment name from `SecureStorage`. A "Configure AI" dialog (desktop dialog / mobile sheet) writes them. For development, optional import from environment variables (`AIDISPATCH_ENDPOINT`, `AIDISPATCH_API_KEY`, `AIDISPATCH_DEPLOYMENT`) on desktop only, copied into SecureStorage on first run.
- Syncfusion license key: read from the same mechanism or a git-ignored partial class; `MauiProgram` registers it if present. README documents obtaining a key.
- Never log keys, headers or full prompts at Information level; log failure kinds only.
- HTTPS only; reject non-HTTPS endpoints except localhost for dev.

## 8. State and recalculation

```
Edit (reassign / reorder / defer) -> DispatchSessionService.Apply(change)
   -> mark assignment pinned
   -> PlanValidationService.Recalculate(plan, affectedVehicles)
        -> Capacity -> Timing -> Alerts -> PlanState
   -> VMs refresh panels; Approve enabled/disabled via CanApprove
```

`Recalculate` is pure and idempotent. Approval: `PlanValidationService.ValidateForApproval` -> if OK, session sets `Approved`, `ApprovalId`, `IsReadOnly`; duplicate approve calls with the same `ApprovalId` are no-ops.

## 9. UI building blocks

| Need | Control and note |
|---|---|
| Intake lists, shipment lists | `SfListView` with item templates; desktop and mobile templates; `SfEffectsView` wrapper for touch feedback |
| Tabs and filters | `SfSegmentedControl` (Packages/Vehicles on mobile; route filter; vehicle selector) |
| Capacity | `SfLinearGauge` (scale 0-100, bar pointer, range colours from state); labelled with text and icon |
| Dialogs / sheets | `SfPopup` centered; `SfBottomSheet` with grabber and sticky footer; one `ModalHost` pattern |
| Loading | `SfShimmer` (genuine loading only), `SfBusyIndicator` (AI call) |
| Manifest | `SfDataGrid` with `GroupColumnDescriptions` on AssignedVehicle, `AllowSorting`, inline filter row, `SearchController`/filtering via `View.Filter`, sticky headers, `SelectionMode=Single`, `AllowEditing=false`; mobile column set swapped through a bindable columns collection; Export via the grid's exporting extensions |
| Theme | Colours as `AppThemeBinding` tokens in `Colors.xaml`; vehicle colours in a `VehicleColorConverter` |

## 10. Testing strategy

- **Unit (xUnit, no MAUI):** eligibility matrix; capacity boundaries (79.9, 80, 90, 90.1, 100, 100.1); timing (loading complete, ETA, Express deadline, shift end, departure); plan state machine; approval gating and duplicate prevention; pinned-change protection; response validator (each rejection reason); seed data integrity (4, 20, route/type counts, no package without an eligible vehicle).
- **ViewModel tests** with fake services: Generate success/failure/invalid, Retry preserves data, reassign limited to eligible, defer requires reason, approve blocked/unblocked, Create New Plan resets.
- **Manual / device checklist:** Android and Windows walk-through of spec acceptance, light and dark, small and large windows, export and print.

## 11. Conventions

- Namespace root `AIDispatchLoadPlanner`. File-scoped namespaces. Nullable enabled.
- Times as `TimeOnly`; display with `h:mm tt`. Units: pounds, cubic feet, minutes.
- IDs are stable strings from seed or validated user input.
- Compiled bindings (`x:DataType`) in all XAML.
- Windows: `MauiXamlInflator=Runtime` workaround as in sibling samples.
- Commit small, task-sized changes; keep `harness/` docs in sync.
