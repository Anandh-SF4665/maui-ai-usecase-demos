# Spec: AI Dispatch Load Planner

UI design: Stitch, "Design with AI" (`https://stitch.google.com/projects/6726236637100671217`). See section 5 and the reconciliation checklist in 5.9.

> **C# validates. AI suggests. The dispatcher decides.**

Contents: 1 Goal and scope, 2 Domain model, 3 Seed data, 4 Business rules, 5 UI design, 6 Pages, 7 Supporting screens, 8 AI behaviour, 9 States, 10 Non-functional requirements, 11 README requirements, 12 Acceptance checklist.

---

## 1. Goal and scope

An AI-assisted logistics dispatch-planning workflow built with Syncfusion .NET MAUI controls, using realistic package, vehicle, route, capacity and timing scenarios.

**Flow:** Package Intake, Generate Dispatch Plan, Dispatch Plan Review, Modify and Approve, Approved Dispatch Manifest, Create New Plan.

**Features:** package, vehicle and route intake; suggested vehicle assignments and stop order; capacity, timing, route and conflict review; shipment reassignment and stop reordering; final plan approval; read-only dispatch manifest; new planning session.

**Supporting experiences:** Package Details, Add Package, Vehicle Details, Add Vehicle, Shipment Details, Reassignment, Planning Considerations, Plan Approval. Desktop uses centered dialogs. Mobile uses bottom sheets.

**Platforms:** Android and Windows are the primary functional validation targets. iOS and macOS (Mac Catalyst) must build. Desktop is a wide workspace; mobile is task-focused with progressive disclosure, sticky actions and bottom sheets.

**Out of scope:** live maps, traffic, GPS, navigation, tracking, driver management, package scanning, physical loading simulation, authentication, backend services, automatic approval, production fleet execution. Also: dashboards, KPI tiles, maps, large charts, chatbot panels, decorative effects.

### 1.1 Responsibility split

| Owner | Responsibilities |
|---|---|
| **C# / ViewModels** | Validate inputs, eligibility, route, handling, capacity, timing. Calculate utilization, loading completion, departure readiness. Recalculate affected vehicles after every change. Detect blocking issues. Validate AI responses. Determine final plan readiness. Manage UI state and commands. |
| **AI planning service** | Suggest vehicle assignments and stop order. Group shipments by route. Prioritize Express. Balance loads. Explain planning considerations. Suggest eligible alternatives. Generate alternative plans. |
| **Dispatcher** | Review inputs and suggestions. Reassign shipments, reorder stops. Schedule shipments for future dispatch. Resolve issues. Approve. Start a new session. |

**AI may not:** invent data, choose an ineligible vehicle, calculate authoritative operational values, apply changes automatically, override dispatcher changes, or approve the plan.

---

## 2. Domain model

Models: `Package`, `Vehicle`, `DeliveryRoute`, `ShipmentAssignment`, `VehicleLoadPlan`, `DispatchPlan`, `OperationalAlert`, `DispatchSession`.

### 2.1 Enumerations

| Enum | Values |
|---|---|
| `PackageType` | Standard, Express, Fragile, Heavy, Refrigerated |
| `VehicleCapability` | FragileHandling, HeavyLift, Refrigeration (Standard and Express need no special capability) |
| `VehicleStatus` | Available, InService (excluded from planning), Unavailable (excluded) |
| `CapacityState` | Normal, NearCapacity, Review, Blocked |
| `PlanState` | SuggestedPlanReady, DispatcherModified, ReadyForApproval, Approved |
| `AlertSeverity` | Info, Warning, Blocking |
| `AlertKind` | Capacity, Timing, Route, Handling, Unassigned, FutureDispatchReason, Departure |
| `AssignmentStatus` | Assigned, FutureDispatch, Unassigned |
| `AssignmentOrigin` | AiSuggested, DispatcherModified (pinned) |

### 2.2 Entities

**Package**: `Id` (`PKG-####`, unique), `Destination` (city, ST), `WeightLb`, `VolumeCuFt`, `Type`, `RouteId`, `DepthMinutes` (drive minutes from the DC along its route; drives travel time), `ExpressDeadline` (12-hour time, required when Type is Express), `HandlingNotes`, `Notes`.
Derived requirement: Fragile needs FragileHandling, Heavy needs HeavyLift, Refrigerated needs Refrigeration.

**Vehicle**: `Id` (`VH-##`, unique), `Name`, `Color` (consistent vehicle colour token), `ServiceRouteIds` (one or more), `DepartureTime` (12-hour), `MaxWeightLb`, `MaxVolumeCuFt`, `Capabilities`, `Status`, `Notes`.

**DeliveryRoute**: `Id` (`R1..R3`), `Name`, `Description`, `Zone` text. Route information is shown inside package and vehicle content, not as a separate map.

**ShipmentAssignment**: `PackageId`, `VehicleId?`, `StopSequence` (1-based within vehicle), `Status`, `Origin`, `FutureDispatchReason?`, `ConsiderationText?` (AI explanation, display only), computed `Eta`, `AlertIds`.

**VehicleLoadPlan** (computed, one per vehicle): ordered assignments, `UsedWeightLb`, `UsedVolumeCuFt`, `WeightPercent`, `VolumePercent`, `UtilizationPercent` (the larger of the two), `CapacityState`, `LoadingCompleteTime`, `DepartureReady`, `RouteEndTime`, alerts, shipment counts by type.

**DispatchPlan**: `PlanState`, vehicle load plans, assignments, alerts, future-dispatch list, `GeneratedAt`, `ApprovedAt?`, `ApprovalId` (duplicate prevention), `IsReadOnly`.

**OperationalAlert**: `Id`, `Kind`, `Severity`, `VehicleId?`, `PackageId?`, `Message` (C# generated), `IsBlocking`.

**DispatchSession**: in-memory only. Holds packages, vehicles, routes, current `DispatchPlan`, pinned dispatcher changes, intake filters, last AI error. `Reset()` clears everything back to seed data.

---

## 3. Seed data (local JSON, `Resources/Raw/dispatch-seed.json`)

One Dallas distribution center (DC). Three delivery routes. Four vehicles. Twenty packages. US destinations, 12-hour time, pounds, cubic feet. All values below are the intended seed. If implementation tuning changes a value, update this table.

### 3.1 Routes

| Id | Name | Destinations |
|---|---|---|
| R1 | West | Irving, Grand Prairie, Arlington, Fort Worth |
| R2 | North | Richardson, Plano, Allen, Frisco, McKinney |
| R3 | South and East | Garland, Mesquite, Rockwall, Lancaster, Duncanville, Waxahachie |

### 3.2 Vehicles

| Id | Name | Colour | Routes | Departs | Max lb | Max cu ft | Capabilities |
|---|---|---|---|---|---|---|---|
| VH-01 | Cargo Van 1 | Blue | R1 | 8:00 AM | 320 | 60 | FragileHandling |
| VH-02 | Reefer Van 2 | Teal | R2 | 8:30 AM | 300 | 55 | Refrigeration, FragileHandling |
| VH-03 | Heavy Truck 3 | Orange | R3 | 9:00 AM | 1,800 | 260 | HeavyLift |
| VH-04 | Flex Van 4 | Purple | R1, R2 | 7:45 AM | 250 | 45 | FragileHandling |

Vehicle colours are fixed per vehicle across every page, chip, group header and alert.

### 3.3 Packages

| Id | Destination | lb | cu ft | Type | Route | Depth (min) | Express deadline |
|---|---|---|---|---|---|---|---|
| PKG-1001 | Fort Worth, TX | 42 | 6 | Standard | R1 | 35 | |
| PKG-1002 | Arlington, TX | 18 | 3 | Express | R1 | 22 | 10:30 AM |
| PKG-1003 | Grand Prairie, TX | 64 | 9 | Standard | R1 | 15 | |
| PKG-1004 | Fort Worth, TX | 27 | 5 | Fragile | R1 | 38 | |
| PKG-1005 | Irving, TX | 12 | 2 | Express | R1 | 12 | 9:30 AM |
| PKG-1006 | Arlington, TX | 85 | 14 | Standard | R1 | 25 | |
| PKG-1007 | Plano, TX | 31 | 5 | Standard | R2 | 28 | |
| PKG-1008 | Frisco, TX | 22 | 4 | Refrigerated | R2 | 38 | |
| PKG-1009 | McKinney, TX | 48 | 7 | Refrigerated | R2 | 50 | |
| PKG-1010 | Richardson, TX | 15 | 2 | Express | R2 | 18 | 10:00 AM |
| PKG-1011 | Allen, TX | 36 | 6 | Fragile | R2 | 34 | |
| PKG-1012 | Plano, TX | 58 | 10 | Standard | R2 | 30 | |
| PKG-1013 | Garland, TX | 44 | 8 | Standard | R3 | 16 | |
| PKG-1014 | Mesquite, TX | 420 | 60 | Heavy | R3 | 20 | |
| PKG-1015 | Waxahachie, TX | 610 | 85 | Heavy | R3 | 45 | |
| PKG-1016 | Rockwall, TX | 19 | 3 | Express | R3 | 30 | 11:00 AM |
| PKG-1017 | Lancaster, TX | 33 | 5 | Standard | R3 | 24 | |
| PKG-1018 | Duncanville, TX | 380 | 52 | Heavy | R3 | 26 | |
| PKG-1019 | Frisco, TX | 16 | 3 | Express | R2 | 40 | 10:15 AM |
| PKG-1020 | Fort Worth, TX | 24 | 4 | Fragile | R1 | 36 | |

Totals: 20 packages, 2,004 lb, 293 cu ft. Types: 7 Standard, 5 Express, 3 Fragile, 3 Heavy, 2 Refrigerated. Routes: R1 7 packages / 272 lb / 43 cu ft; R2 7 / 226 lb / 37 cu ft; R3 6 / 1,506 lb / 213 cu ft.

### 3.4 Timing constants (JSON-configurable, defaults)

| Constant | Value |
|---|---|
| Dock loading start (all vehicles, parallel) | 7:15 AM |
| Loading minutes per package | Standard 3, Express 3, Fragile 6, Refrigerated 8, Heavy 15 |
| Service minutes per stop | 8 |
| Travel time, DC to first stop | first stop `DepthMinutes` |
| Travel time between stops | absolute difference of `DepthMinutes` |
| Driver shift end (route must finish by) | 5:00 PM |

### 3.5 Scenarios the data must support

| Scenario | How it appears |
|---|---|
| Typical suggested plan | R1 on VH-01 (272 lb of 320, 85%, Near Capacity), R2 on VH-02 (226 lb of 300, 75%, Normal), R3 on VH-03 (1,506 lb of 1,800, 84%, Near Capacity). VH-04 is lightly used or takes balancing moves from R1 and R2. |
| Capability constraint | Refrigerated (PKG-1008, 1009) eligible only for VH-02. Heavy (PKG-1014, 1015, 1018) eligible only for VH-03. Fragile packages (R1 and R2) are eligible for VH-01, VH-02 and VH-04 on a matching route; VH-03 has no FragileHandling, and no R3 package is Fragile. |
| Reassignment alternatives | R1 and R2 non-special packages can move to VH-04; R1 packages cannot move to VH-02. |
| Capacity blocker | Moving enough R1/R2 packages to VH-04 (250 lb / 45 cu ft) exceeds 100%. |
| Timing blocker | Reordering R2 so Express PKG-1010 (10:00 AM) or PKG-1019 (10:15 AM) is served after many stops makes its ETA later than its deadline. |
| Departure readiness | VH-04 departs 7:45 AM with 30 minutes of loading budget; too many packages makes loading complete after departure. |
| Future dispatch | Any shipment can be deferred with a required reason; it leaves capacity and stop sequence. |

---

## 4. Business rules

### 4.1 Validation rules

1. Packages and vehicles require valid identity, route, capacity, capability, timing and handling data.
2. AI receives only C#-approved vehicle choices.
3. Route, handling, capacity, loading time and departure timing must remain valid.
4. Shipments may be reassigned only to eligible vehicles.
5. Operational states recalculate after every dispatcher change.
6. Dispatcher changes cannot be silently overwritten.
7. Future-dispatch shipments require a recorded reason.
8. Unresolved shipments and blocking issues prevent approval.
9. Final approval requires C# validation, dispatcher action and duplicate prevention.
10. Failures preserve valid inputs and the current plan whenever possible.
11. The approved manifest is read-only and retains every shipment type.
12. Create New Plan resets the session and returns to Package Intake.

### 4.2 Eligibility (EligibilityValidationService)

A vehicle is eligible for a package when all hold: vehicle `Status` is Available; vehicle `ServiceRouteIds` contains the package route; vehicle capabilities satisfy the package type requirement; the package alone fits the vehicle maximums. Eligibility is independent of current load. Load-dependent checks are capacity and timing results (alerts), so the dispatcher can see why an eligible move causes a blocker.

Ineligible vehicles are never offered in reassignment, never sent to AI, and are rejected if AI returns them.

### 4.3 Capacity (CapacityCalculationService)

`WeightPercent = usedLb / maxLb`, `VolumePercent = usedCuFt / maxCuFt`, `Utilization = max(weight, volume)`. Future-dispatch and unassigned shipments do not count.

| State | Utilization | Blocking? | Text | Icon (Material) | Colour |
|---|---|---|---|---|---|
| Normal | below 80% | no | "Normal" | check_circle | green |
| Near Capacity | 80% to 90% | no | "Near Capacity" | info | amber |
| Review | above 90% through 100% | no (warning) | "Review" | warning | orange |
| Blocked | above 100% | **yes** | "Over Capacity" | block | red |

Boundaries: exactly 80% is Near Capacity; exactly 90% is Near Capacity; above 90% is Review; exactly 100% is Review; above 100% is Blocked.

### 4.4 Timing (TimingCalculationService)

- `LoadingComplete = dockStart + sum(loadMinutes of assigned packages)`.
- `DepartureReady = LoadingComplete <= vehicle.DepartureTime`. Not ready is a **Blocking** Departure alert.
- Stops are served in `StopSequence`. `ETA(stop 1) = departure + depth(stop 1) + 0`. For stop *n*: `ETA(n) = ETA(n-1) + service + abs(depth(n) - depth(n-1))`. Arrival time is the ETA; service follows.
- `RouteEnd = ETA(last) + service`. After shift end is a **Blocking** Timing alert.
- An Express stop with ETA after its `ExpressDeadline` is a **Blocking** Timing alert. ETA within 15 minutes of deadline is a Warning.
- Display times are 12-hour (`h:mm tt`).

### 4.5 Plan state machine (PlanValidationService)

| State | Entered when |
|---|---|
| Suggested Plan Ready | AI result validated and accepted by C#, no dispatcher edit yet |
| Dispatcher Modified | any reassign, reorder or future-dispatch change after the suggestion |
| Ready for Approval | after any dispatcher change, when there is no Blocking alert, no Unassigned shipment, and every FutureDispatch has a reason. An unmodified suggested plan with zero blockers is also approvable from Suggested Plan Ready. |
| Approved | dispatcher confirmed in the Approve dialog and final C# validation passed |

Approve button is enabled only when: zero Blocking alerts, zero Unassigned shipments, all future-dispatch reasons present, not already approved. The Approve dialog re-runs validation immediately before commit; a second submit with the same `ApprovalId` is ignored (duplicate prevention).

### 4.6 Alerts

Alerts are C#-generated strings with severity, icon and vehicle colour context. Blocking alerts list on the vehicle panel (desktop) or alerts block (mobile) and in "Shipments Needing Attention". Warnings do not block approval but are listed in the approval review.

### 4.7 Manual change protection

Any reassign, reorder or defer marks the assignment `Origin = DispatcherModified` (pinned). Regeneration or alternative plan: pinned items are passed to AI as fixed constraints, validated again, and are never moved. If the new AI result contradicts a pinned item, the result is invalid. Generate Alternative Plan shows the alternative as a preview that the dispatcher accepts or discards. C# applies it, not AI.

---

## 5. UI design

Source: Stitch project (see top). This section transcribes the intended design so the spec stands alone. Layout is chosen by window width: **Desktop and tablet layout at width of 900 dp or more; mobile layout below 900 dp.** Use one set of ViewModels; swap templates through width-based visibility (repo pattern: `WidthToBooleanConverter`, `WidthToGridLengthConverter`).

### 5.1 Visual language

- Professional logistics appearance. Calm neutral surfaces, one primary action colour, clear semantic colours.
- Efficient desktop information density; touch-friendly mobile (44 px targets, comfortable spacing).
- Consistent vehicle colours (3.2) on chips, group headers, gauge fills and alerts.
- Semantic colours: green (normal/ready), amber (near capacity/warning), orange (review), red (blocked/blocking), blue (info/AI suggestion).
- Each state uses **text + icon + colour**. AI-originated text is labelled "AI suggestion" with a sparkle icon; computed values carry no AI label.
- Light and dark themes via `AppThemeBinding` and `DynamicResource`.
- Progressive disclosure: details behind expanders, dialogs and sheets.
- Forbidden: dashboards, KPI tiles, maps, large charts, chatbot panels, decorative effects, horizontal card scrolling, unnecessary nested scrolling on mobile.

### 5.2 App chrome

Single-window app. Header with app name "AI Dispatch Load Planner", a step indicator (1 Package Intake, 2 Dispatch Plan Review, 3 Approved Dispatch Plan) showing current step, and a context line (Dallas DC, planning date). Steps are not freely navigable: Page 2 opens only after a validated plan; Page 3 only after approval. Navigation through `NavigationService`; no Shell tabs.

### 5.3 Page 1: Package Intake (input-focused)

Purpose: prepare packages, vehicles, route information and departures before generating a plan. **No assignments or planning results appear on this page.**

Controls: SfListView, SfSegmentedControl, SfPopup, SfBottomSheet, SfBusyIndicator, SfShimmer, SfEffectsView.

**Desktop (unified input workspace):**

```
+--------------------------------------------------------------------------------+
| AI Dispatch Load Planner     [1 Intake]--[2 Review]--[3 Manifest]   Dallas DC    |
+--------------------------------------------------------------------------------+
| Route: [All][R1 West][R2 North][R3 South/East]  (SfSegmentedControl)           |
+----------------------------------------------+---------------------------------+
| PACKAGES (20)         [Search] [Type v] [+Add]| VEHICLES (4)             [+Add]  |
| SfListView rows:                              | SfListView rows:                |
| PKG-1001 Fort Worth  Standard  42 lb  6 cu ft | [blue] VH-01 Cargo Van 1        |
|   R1 West                                     |  R1 West | Departs 8:00 AM      |
| PKG-1002 Arlington   Express 10:30 AM ...     |  320 lb / 60 cu ft | Fragile    |
| ...                                           | [teal] VH-02 Reefer Van 2 ...   |
+----------------------------------------------+---------------------------------+
| 20 packages | 4 vehicles | 2,004 lb | 293 cu ft              [Generate Dispatch Plan]|
+--------------------------------------------------------------------------------+
```

- Two side-by-side lists (packages wider, vehicles narrower) plus route filter and a footer summary bar. The footer figures are plain input totals, not KPI tiles.
- Package row: ID, destination, type badge (icon + text), weight, volume, route chip, Express deadline when Express. Vehicle row: colour swatch, ID and name, route chips, departure time, capacities, capability chips, status.
- Row tap opens Package Details / Vehicle Details dialog. SfEffectsView gives touch feedback.
- Search and type filter for packages; search for vehicles; route segmented filter applies to both.

**Mobile (two states in one page):**

```
+--------------------------+
| AI Dispatch Load Planner |
| 1 Intake - Dallas DC     |
| [ Packages | Vehicles ]  |  SfSegmentedControl
| [Search]  [Filter v]     |
| PKG-1001  Standard       |  compact vertical list, route shown in the row
|  Fort Worth - R1 - 42 lb |
| PKG-1002  Express        |
| ...                      |
|                    [ + ] |
| [ Generate Dispatch Plan]|  sticky bottom action
+--------------------------+
```

- Packages and Vehicles are two states of the same page, switched with SfSegmentedControl. Both are compact vertical lists. Route information appears inside the package and vehicle content. Sticky **Generate Dispatch Plan** at the bottom. Add through a floating **+** or a header action. Details and Add use bottom sheets.

**Behaviour:**

- Load local data (SfShimmer only while data genuinely loads), then lists.
- Empty data or no filter results: empty state with message and a Clear filters or Add action.
- **Details**: read-only, with Edit and Delete. Edit is inline in the same dialog/sheet. Delete asks for inline confirmation ("Delete PKG-1004? Cancel / Delete"), no secondary dialog.
- **Generate Dispatch Plan:** disabled with an explanation if validation of inputs fails (for example a package with no eligible vehicle). Otherwise it shows an SfBusyIndicator overlay "Generating suggested plan". C# builds the allowed-choices request, calls AI, validates the response, and only then navigates to Page 2. On missing credentials, service failure or invalid response, stay on Page 1, show the error with **Retry**, keep all data. Deleting or editing a package or vehicle after a plan exists is only possible after Create New Plan (the plan is session-owned).
- A package with **zero eligible vehicles** is flagged on its row ("No eligible vehicle") and blocks generation with a message; the dispatcher fixes inputs.

### 5.4 Page 2: Dispatch Plan Review (vehicle-first)

Purpose: review and modify the suggested plan before approval.

Controls: SfListView, SfSegmentedControl, SfLinearGauge, SfPopup, SfBottomSheet, SfBusyIndicator, SfEffectsView.

Flow: select vehicle, review capacity, schedule, considerations and alerts, inspect shipments, reassign or reorder, resolve issues, approve.

**Desktop: four vehicle-first panels** (one per vehicle, in vehicle order, equal width, each scrolls independently inside the workspace):

```
+------------------------------------------------------------------------------------+
| Plan: [Dispatcher Modified]  Blocking: 1  Warnings: 2  [Alt plan] [Approve Dispatch Plan]
+---------------+---------------+---------------+------------------------------------+
| [blue] VH-01  | [teal] VH-02  | [orange] VH-03| [purple] VH-04                     |
| Cargo Van 1   | Reefer Van 2  | Heavy Truck 3 | Flex Van 4                         |
| Capacity gauge| ...           |               |                                    |
|  85% Near Cap | (SfLinearGauge: weight and volume)                                |
| Schedule:     | Loading done 7:46 AM | Departs 8:00 AM | Route ends 12:10 PM      |
| Capabilities  |                                                                    |
| Alerts (n)    | icon + text per alert                                              |
| Considerations| AI suggestion text (collapsed by default)                          |
| Route assess. | Route R1 West match, stops 7                                       |
| Adjustments   | Dispatcher changes: 2 (reassigned in, deferred)                    |
| Shipments     | 1 PKG-1005 Irving  Express  ETA 8:12 AM  [..]                      |
|  (SfListView) | 2 PKG-1003 ...                                                     |
+---------------+---------------+---------------+------------------------------------+
```

Panel content, in order: vehicle header (colour, ID, name, route, status); capacity block (two **SfLinearGauge** bars for weight and volume with state text, icon and colour; numeric label `lb used / max`); schedule (loading complete, departure with Ready/Not ready, route end); capability chips; alerts (blocking first); route assessment; dispatcher adjustments summary; AI planning considerations (collapsible, labelled AI suggestion); assigned shipments **SfListView** with stop number, ID, destination, type badge, weight, ETA, an indicator when dispatcher-modified, and row actions (Details, Assign to another vehicle, Move up, Move down, Mark for future dispatch).

Header: plan state badge, counts of blocking issues and warnings, **Generate Alternative Plan**, **Approve Dispatch Plan** (disabled with tooltip/reason while blocked). Below panels: **Future dispatch** list (collapsed) when non-empty, and **Shipments Needing Attention** when any exist.

**Mobile:**

```
+--------------------------+
| 2 Review  [Modified]     |
| +------+ +------+        |
| |VH-01 | |VH-02 |        |  2 x 2 vehicle selector (SfSegmentedControl or selector tiles)
| |85%   | |75%   |        |
| +------+ +------+        |
| |VH-03 | |VH-04 |        |
| +------+ +------+        |
| [Selected vehicle hero]  |  colour, name, route, capacity gauge, state text
| Operational snapshot     |  loading complete, departure, route end
| Alerts                   |
| > Details (collapsible)  |  capabilities, route assessment, considerations, adjustments
| Shipments  [Reorder Stops]|
| 1 PKG-1005 Express ...   |  compact rows
| Shipments Needing Attention (n) |
| [ Approve Dispatch Plan ]|  sticky approval action
+--------------------------+
```

- 2 x 2 vehicle selector; selecting a vehicle updates a single content area. No horizontal card scrolling.
- **Reorder Stops mode:** toggled from the shipments header; rows show drag handles with move up/down buttons for accessibility; Done exits and triggers recalculation. Reordering is local until Done.
- Shipment row tap opens Shipment Details bottom sheet.
- Sticky Approve action; opens Approve Dispatch Plan bottom sheet. Disabled with a one-line reason when blocked.

**Dispatcher actions:** view shipment details and considerations; assign to another eligible vehicle; reorder stops; mark for future dispatch (reason required); review shipments needing attention; generate alternative plan; approve.

**Behaviour:** after each change, `PlanValidationService` recalculates only affected vehicles (source and target), updates alerts and plan state, and records the change as pinned. If AI considerations are missing for a changed shipment, show nothing rather than invent text; offer "Explain" only through the Planning Considerations dialog (C# facts only unless AI is available).

### 5.5 Page 3: Approved Dispatch Plan (SfDataGrid-centred)

Purpose: finalized, read-only manifest.

Controls: SfDataGrid, SfPopup, SfBottomSheet.

**Desktop:** SfDataGrid is the primary element, filling the workspace. Header row with approval stamp (approved time, ApprovalId) and actions **Export**, **Print**, **Create New Plan**. Above the grid a single-line route summary and execution summary (vehicles dispatching, shipments dispatching, future-dispatch count; plain text, not KPI tiles). Search box and filter row.

Columns (desktop): Stop, Shipment ID, Destination, Type (badge), Route, Weight, Volume, Express deadline, ETA, Status (Dispatching / Future Dispatch). Grouped by **Assigned Vehicle** (group header: colour, vehicle name, shipments count, utilization state text). A **Future Dispatch** group lists deferred shipments with their reasons (Reason column visible for that group, or in details).

**Mobile:** three columns only: **Shipment**, **Destination**, **Status**. Rows **grouped by Assigned Vehicle**, so there is **no Vehicle column**. Every row shows **one type badge**, including Standard. Minimum row height **56 px**. **No default horizontal scrolling.** Sticky header; groups expand/collapse. Row tap opens Shipment Details in **read-only mode** (the reused Shipment Details sheet with edit actions hidden). Actions (Export, Print, Create New Plan) in a header overflow or sticky bar.

**SfDataGrid capabilities:** search, sort, inline filtering; grouping by assigned vehicle; row selection; sticky headers; expandable groups; export; responsive read-only columns (`AllowEditing=false`, no context menus that mutate).

**Behaviour:** read-only (no edit, delete, drag). **Export:** XLSX (and PDF) of the grid honouring current grouping, via the grid exporting API; **Print:** PDF rendering of the manifest sent to the platform print/share target. Both report success or failure in a snackbar-style message; failure leaves the page unchanged. **Create New Plan:** confirmation prompt (SfPopup / bottom sheet), then `DispatchSessionService.Reset()` and navigate to Package Intake with seed data restored.

### 5.6 Supporting screens (one pattern)

**Desktop:** every supporting screen is a **centered SfPopup dialog** with a consistent structure: title bar with close, scrollable body, footer with primary and secondary actions. Max width about 560 dp (approve dialog about 720 dp). Backdrop dims; Esc and close dismiss. **Mobile:** every supporting screen is the **same reusable SfBottomSheet pattern**: grabber, title, scrollable body, sticky footer. Both host the same content views bound to the same ViewModels.

| Screen | Page | Content |
|---|---|---|
| Package Details | 1 | Read-only fields (ID, destination, weight, volume, type, route, handling, notes, Express deadline); **Edit** switches fields to inline edit; **Delete** shows inline confirmation |
| Add Package | 1 | Package ID, destination, weight, type, route, handling, notes (volume and Express deadline when applicable); validation messages inline; Add / Cancel |
| Vehicle Details | 1 | Read-only vehicle identity, routes, departure, capacities, capabilities, status, notes; inline Edit; inline Delete confirmation |
| Add Vehicle | 1 | Vehicle identity, route(s), departure, capacities, capabilities, status, notes; Add / Cancel |
| Shipment Details | 2 and 3 | Shipment, route, vehicle (colour), handling, planning considerations, notes, ETA, status; actions on Page 2 (Assign to another vehicle, Mark for future dispatch); read-only on Page 3 |
| Assign to Another Vehicle | 2 | List of **eligible alternatives only**, each with capacity after move (state text/icon/colour), route match, capability support, timing impact (ETA change, departure readiness); Select and Confirm; ineligible vehicles not shown |
| Planning Considerations | 2 | Route match, capacity, timing, capability support, alternatives; AI text labelled; C# facts always shown |
| Approve Dispatch Plan | 2 | Final review: per-vehicle shipment count, capacity state, timing; list of alerts (warnings acknowledged); future-dispatch shipments with reasons; confirmation checkbox "I have reviewed the plan" ; **Approve** runs final validation and commits; failure shows blockers |

Validation messages in forms are inline, text + icon. Required fields are marked. Numeric fields use numeric keyboards and bounds (weight greater than 0, volume greater than 0).

### 5.7 Accessibility and responsiveness

- `SemanticProperties` on all interactive elements and gauges (name, description, state text).
- Colour is never the only indicator.
- Focus order logical; keyboard operation on desktop (Tab, Enter, Esc, arrow keys in lists).
- Minimum 44 px targets, 56 px manifest rows on mobile, 4.5:1 contrast for text in both themes.
- Layout reflows at 900 dp; no horizontal scrolling by default on mobile.
- Text scales with system font size without clipping the primary actions.

### 5.8 Application states (UI)

Loading local data (SfShimmer), generating the suggested plan (SfBusyIndicator), empty data or no filter results, missing credentials, planning-service failure with Retry, invalid planning response, blocking issues, ready for approval, approved and read-only. Section 9 gives the copy and behaviour. Use SfShimmer only during genuine loading.

### 5.9 Stitch reconciliation checklist

Automation could not read the Stitch project. A human or tool that can open it should verify, then update this section, `harness/plan.md` (Open Questions) and the affected tasks:

- [ ] Screen inventory matches 5.3 to 5.6 (3 pages plus 8 supporting screens, desktop and mobile variants).
- [ ] Desktop Intake: two-list workspace versus single-list layout; position of Generate action.
- [ ] Desktop Review: four equal panels and their section order.
- [ ] Mobile Review: 2 x 2 selector, hero, snapshot, alerts, collapsible details, Reorder Stops, sticky approve.
- [ ] Manifest: desktop columns and group header content; mobile three columns, 56 px rows, type badge on every row.
- [ ] Colour tokens: vehicle colours, semantic colours, light and dark palettes.
- [ ] Typography, spacing, corner radii, iconography set.
- [ ] Dialog and bottom-sheet dimensions and footers.
- [ ] Copy text for empty, error, and confirmation states.

---

## 6. Pages (summary)

| # | Page | ViewModel | Primary controls | Gate |
|---|---|---|---|---|
| 1 | Package Intake | `PackageIntakeViewModel` | SfListView, SfSegmentedControl, SfPopup, SfBottomSheet, SfBusyIndicator, SfShimmer, SfEffectsView | none |
| 2 | Dispatch Plan Review | `DispatchPlanReviewViewModel` | SfListView, SfSegmentedControl, SfLinearGauge, SfPopup, SfBottomSheet, SfBusyIndicator, SfEffectsView | C#-validated suggested plan exists |
| 3 | Approved Dispatch Plan | `ApprovedDispatchPlanViewModel` | SfDataGrid, SfPopup, SfBottomSheet | plan approved |

### 6.1 Page validations

**Package Intake:** four vehicles and twenty packages load; search, filters, details, add, inline edit and delete confirmation work; no assignment is created; Generate sends AI only C#-approved vehicle choices per package; invalid planning responses are rejected; failures preserve local data and provide Retry; Page 2 opens only after C# validates the suggested plan.

**Dispatch Plan Review:** all four vehicle assignments available; reassignment limited to eligible vehicles; capacity, timing, route and handling recalculate after changes; manual changes never silently overwritten; future-dispatch needs a reason; blocking issues prevent approval; service failures preserve the current plan; approval requires final C# validation and dispatcher action.

**Approved Dispatch Plan:** manifest is read-only; SfDataGrid is the primary element; every shipment retains its type badge; vehicle groups expand and collapse; Export and Print work; Create New Plan resets the session and returns to Package Intake.

---

## 7. User flow

Package Intake, Generate Dispatch Plan, Dispatch Plan Review, Modify Assignments or Reorder Stops, Resolve Blocking Issues, Approve Dispatch Plan, Approved Dispatch Manifest, Export or Print, Create New Plan.

---

## 8. AI behaviour

Detailed contract in `harness/architecture.md` section 6. Requirements:

1. **Provider:** an OpenAI-compatible chat-completions endpoint (Azure OpenAI by default, consistent with other samples). Non-streaming, JSON-only response, 30 second timeout, cancellable.
2. **Request:** only packages with `allowedVehicleIds` (from `EligibilityValidationService`), vehicle summaries (ID, route, departure, capacities, capabilities), pinned assignments as fixed constraints, timing constants. No free text from the dispatcher beyond package notes (sanitised and length-capped).
3. **Response schema:** assignments (`packageId`, `vehicleId`, `stopSequence`, `consideration` short text), alternatives per package (`vehicleIds` subset of allowed, `reason`), and plan-level `summary`. No numeric operational values are read from it.
4. **Validation (C#):** valid JSON and schema; every package exactly once; `vehicleId` in that package's allowed set; stop sequences contiguous from 1 per vehicle; no unknown IDs; pinned items unchanged; text length caps. Any failure marks the response invalid, discards it, shows "invalid planning response" with Retry, and leaves the current data and plan untouched.
5. **After validation:** C# recomputes all capacity, timing and alerts. A validated response may still produce blocking alerts (for example overweight); the plan still opens on Page 2, with blockers displayed. (Rule: "validates" means well-formed and eligible, not operationally perfect.)
6. **Generate Alternative Plan:** same contract with pinned items fixed and the current plan marked "avoid identical"; result is previewed and applied only by dispatcher confirmation.
7. **Prompt-injection posture:** package notes and handling text are untrusted data; they are delimited in the prompt, length-limited, and AI output is only accepted through the strict schema.
8. **Credentials:** never committed. Configured through the mechanism in architecture section 7. Missing credentials give a clear state with a Configure action; nothing is faked.

---

## 9. States

### 9.1 Capacity states

See 4.3. Every state shows text, icon and colour.

### 9.2 Plan states

Suggested Plan Ready, Dispatcher Modified, Ready for Approval, Approved (4.5). Shown as a badge in the Review header and on the manifest.

### 9.3 Application states

| State | Trigger | UI | Recovery |
|---|---|---|---|
| Loading local data | App start, new plan | SfShimmer list placeholders | automatic |
| Generating suggested plan | Generate / Retry / Alternative | SfBusyIndicator overlay with message; actions disabled | Cancel button |
| Empty data | no packages or vehicles | empty state with Add action; Generate disabled | add data |
| No filter results | filter returns nothing | message with Clear filters | clear |
| Missing credentials | no AI configuration | inline banner and dialog "AI is not configured" with Configure | configure then Retry |
| Planning-service failure | network, timeout, HTTP error | error banner with **Retry**; local data preserved | Retry |
| Invalid planning response | schema or eligibility check fails | "The planning response was not valid and was discarded" with **Retry**; no output shown | Retry |
| Blocking issues | any Blocking alert | red alerts; Approve disabled with reason | resolve |
| Ready for approval | no blockers, none unresolved | Approve enabled; state badge | approve |
| Approved and read-only | approved | Page 3; edit actions removed | Create New Plan |

**Failure handling:** preserve local data after failures; never display fabricated output; SfShimmer only for genuine loading.

---

## 10. Non-functional requirements

- .NET MAUI (`net10.0`) with MVVM (CommunityToolkit.Mvvm). No business logic in code-behind.
- Shared desktop and mobile ViewModels; responsive light and dark layouts.
- Local JSON or in-memory data; **no backend**; `DispatchSessionService` is an in-memory singleton.
- Secure AI credential handling (architecture section 7).
- Android and Windows functional validation; iOS and macOS build compatibility. Use only cross-platform APIs, with platform-specific code isolated in `Platforms/` and partial services (print, file save).
- Syncfusion license key registered in `MauiProgram` from configuration, never hard-coded in the repo.
- Performance: validation of the seeded dataset completes in well under 100 ms; UI never blocks on AI (async with busy overlay).
- Suitable for GitHub and showcase.syncfusion.com: self-contained, no private services.

---

## 11. README requirements

Setup; AI configuration; assumptions; controls used; supported platforms; build steps; validation ownership; session lifecycle; scope exclusions. Plus a short "C# validates, AI suggests, dispatcher decides" explainer, the AI flow, and a screenshots or GIF placeholder.

---

## 12. Acceptance checklist

Status at the end of Phase 8. The key:

- `[x]` proven by automated tests that run here.
- `[~]` the logic is tested, but the screen has not been run on a device.
- `[ ]` not verified.

- [~] 4 vehicles and 20 packages load from local data (seed integrity tested; loading from the app package not run)
- [~] Intake: search, filters, details, add, inline edit, delete confirmation work on desktop and mobile (ViewModels tested; views not run)
- [x] No assignment exists before Generate
- [x] AI request contains only C#-approved vehicles per package
- [x] Invalid AI responses are rejected (unknown ID, ineligible vehicle, missing package, duplicate package, pinned conflict, malformed JSON, and more)
- [~] Failure keeps data and offers Retry; missing credentials state works (ViewModels tested; panels not seen)
- [x] Page 2 opens only after C# validates the suggested plan
- [x] Reassignment lists eligible vehicles only; reorder recalculates ETAs and alerts
- [x] Capacity boundaries 80, 90, 100% behave per 4.3
- [x] Future-dispatch needs a reason; blocking issues and unassigned shipments prevent approval
- [x] Dispatcher changes are not overwritten by regeneration or alternative plan
- [x] Approve runs final validation and ignores duplicate submits
- [~] Manifest: read-only SfDataGrid, grouped by vehicle, search, sort, filter, selection, sticky header, expand and collapse, Export, Print (rows, groups, search and export outcomes tested; the grid, export file and print not run)
- [~] Mobile manifest: Shipment / Destination / Status, grouped, type badge on every row including Standard, rows 56 px or more, no horizontal scroll (data and column set built; layout not run)
- [x] Create New Plan resets the session and returns to Package Intake
- [~] Desktop dialogs and mobile bottom sheets share ViewModels (one modal service and one content view per ViewModel; hosts not run)
- [~] Light and dark themes; state = text + icon + colour (every token exists in both themes, text and state colours meet WCAG AA, every state has text and an icon; screens not seen)
- [x] No secrets committed (searched files and history; see security-review.md)
- [x] README complete (spec section 11)
- [~] Android: the Debug build succeeds with 0 warnings and packages an APK; not run on a device
- [ ] Windows built and validated
- [ ] iOS and macOS build
