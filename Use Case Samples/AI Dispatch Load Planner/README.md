# AI Dispatch Load Planner: Human-Controlled AI Planning in .NET MAUI

A dispatch-planning sample for .NET MAUI and Syncfusion controls. A dispatcher loads packages and vehicles, asks AI to suggest which vehicle carries each package and in what stop order, reviews and changes that suggestion, approves it, and gets a read-only manifest.

> C# validates. AI suggests. The dispatcher decides.

The sample shows how to use AI in a workflow where mistakes cost money. AI never sees an option that C# has not approved. AI cannot apply a change, overwrite a dispatcher's edit or approve a plan. Every number on screen (capacity, arrival time, alerts) comes from C# code that has unit tests.

**Who it is for:** developers who evaluate Syncfusion .NET MAUI controls, product teams who explore logistics apps, and dispatch coordinators who want to see what human-controlled AI planning looks like.

## Screenshots

Screenshots and a short GIF are not included yet. The sandbox that produced this code could not run the app on a device. Add them under `docs/` once you have run it, and link them here.

## What the app does

The app has three pages. You move forward through them in order.

| Page | What you do there |
|---|---|
| 1. Package Intake | Review 20 packages and 4 vehicles. Search, filter by route or type, add, edit and delete. Select **Generate Dispatch Plan**. No assignment exists on this page. |
| 2. Dispatch Plan Review | Check each vehicle's capacity, schedule and alerts. Reassign shipments, reorder stops, move a shipment to a future dispatch, ask for an alternative plan, then approve. |
| 3. Approved Dispatch Plan | Read the final manifest in a grid grouped by vehicle. Search, sort, filter, export to Excel, print to PDF, or start a new plan. |

Page 2 opens only after C# validates the suggested plan. Page 3 opens only after you approve.

C# raises alerts as it recalculates. A **blocking alert** (for example an over-capacity vehicle or a late Express shipment) stops approval until you resolve it. A **warning** (for example a vehicle near capacity) is listed in the approval review but does not stop approval.

On a wide window (900 dp or more) the app uses a desktop layout: four vehicle panels side by side and centered dialogs. On a narrow window it uses a phone layout: a 2 by 2 vehicle selector, one vehicle at a time and bottom sheets. Both layouts share the same ViewModels, so resizing the window keeps your work.

## Who does what

| Owner | Responsibilities |
|---|---|
| C# | Validates every input. Decides which vehicles are eligible for each package. Calculates weight and volume use, loading time, arrival times and alerts. Rejects invalid AI responses. Decides whether a plan can be approved. |
| AI | Suggests a vehicle and a stop order for each package. Writes short planning considerations. Suggests an alternative plan on request. |
| Dispatcher | Reviews the suggestion. Reassigns, reorders and defers shipments. Resolves blocking issues. Approves the plan. Starts a new plan. |

Here is a concrete case. Package PKG-1008 is refrigerated, so only the reefer van VH-02 can carry it. C# sends AI a package list in which PKG-1008 allows only `VH-02`. If AI answers with `VH-01` anyway, C# rejects the whole response, shows "The suggested plan was rejected" with a Retry button, and keeps your data and current plan unchanged.

## How a plan is generated

1. You select **Generate Dispatch Plan**.
2. C# builds a request. Each package lists only the vehicles that serve its route, support its handling needs, fit its size and are available. Packages with no eligible vehicle block generation, so you fix them first.
3. Your earlier edits go with the request as fixed constraints. Package notes are cleaned, limited to 200 characters and marked as untrusted text.
4. The AI service answers with JSON only.
5. C# checks the answer. It must be valid JSON, cover every package exactly once, use only allowed vehicles, number stops without gaps, keep every pinned edit, and keep its text short. Any failure discards the whole answer.
6. A valid answer is turned into a plan. C# calculates all capacity, timing and alerts itself. The numbers in the AI text are never used.
7. The plan opens on Page 2. It can still contain blocking alerts, for example an overloaded vehicle. You resolve them before you approve.

Failures never create output. A missing key, a timeout, a network error, an HTTP error and an invalid response each show a message with what was kept. Retry is offered where it can help.

## Try these scenarios

The sample data is built to show each rule.

- **Near capacity:** In the suggested plan VH-01 carries 272 lb of 320 lb, which is 85 percent. It shows "Near Capacity" with a warning icon and amber color.
- **Late Express shipment:** On VH-02, move PKG-1010 (due by 10:00 AM) to the last stop. Its arrival becomes about 10:40 AM. C# marks it late, adds a blocking alert and disables **Approve**. Move it back to clear the alert.
- **Over capacity:** Reassign PKG-1001, PKG-1003, PKG-1006, PKG-1007 and PKG-1012 to VH-04 (250 lb, 45 cu ft). The vehicle goes above 100 percent and becomes Blocked.
- **Departure not ready:** VH-04 leaves at 7:45 AM and loading starts at 7:15 AM, so it has 30 minutes to load. Move all 12 non-refrigerated R1 and R2 shipments to it. Loading then takes 45 minutes, so C# marks the departure as not ready.
- **Future dispatch:** Choose **Mark for future dispatch** on any shipment. You must give a reason. The shipment leaves the vehicle's load and stop order, and appears in the Future Dispatch group of the manifest.
- **Protected edits:** Reassign a shipment, then select **Generate Alternative Plan**. The alternative keeps your change. A response that moves it is rejected.

## Capacity states

The state uses the larger of the weight and volume percentages. Each state shows text, an icon and a color.

| State | Range |
|---|---|
| Normal | Below 80% |
| Near Capacity | 80% to 90% |
| Review | Above 90% up to 100% |
| Blocked | Above 100% |

## Controls used

| Control | Where it is used |
|---|---|
| `SfDataGrid` | The approved manifest: grouping by vehicle, sorting, inline filter row, selection, expandable groups, export to Excel and PDF. |
| `SfListView` | Package and vehicle lists on Page 1. Shipment lists on Page 2. |
| `SfSegmentedControl` | Packages and Vehicles tabs, and the route filter. |
| `SfLinearGauge` | Weight and volume use for each vehicle. |
| `SfPopup` | Centered dialogs on desktop. |
| `SfBottomSheet` | Sheets on phones. The dialogs and the sheets show the same content. |
| `SfBusyIndicator` | Shown while AI runs. |
| `SfShimmer` | Shown only while local data loads. |
| `SfEffectsView` | Touch feedback on list rows. |

## Sample data and assumptions

The data is local JSON in `AIDispatchLoadPlanner/Resources/Raw/dispatch-seed.json`. The app has no backend.

- One distribution center in Dallas, Texas. Three routes: R1 West, R2 North and R3 South and East.
- Four vehicles with different capacities and abilities. VH-02 is refrigerated, VH-03 has a heavy lift, and VH-04 can serve R1 and R2.
- Twenty packages: 7 Standard, 5 Express, 3 Fragile, 3 Heavy and 2 Refrigerated. Together they weigh 2,004 lb and fill 293 cu ft.
- Units are pounds, cubic feet and 12-hour time.
- Loading starts at 7:15 AM for every vehicle. Loading takes 3 minutes for Standard and Express, 6 for Fragile, 8 for Refrigerated and 15 for Heavy.
- Each stop takes 8 minutes. Drive time between stops is the difference in their minutes from the depot.
- A driver's route must end by 5:00 PM.
- The planning date is a fixed demo date, so the arrival times are the same on every run.

These figures are invented for the demo. Change them in the JSON file and the tests that read it.

## Supported platforms

| Platform | Intended status |
|---|---|
| Android | Primary target. A Debug APK was produced in earlier verification; the current Windows Android workload fails during AAPT2 resource compilation. |
| Windows | Primary target. Release build and framework-dependent publish succeed. Not run on a device. |
| iOS | Should build. Not tested. |
| macOS (Mac Catalyst) | Should build. Not tested. |

See [Verification status](#verification-status) for what has and has not been checked.

## Prerequisites

- .NET 10 SDK.
- The .NET MAUI workload: `dotnet workload install maui`.
- For Android: the Android SDK and a JDK. Visual Studio installs them. From the command line run `dotnet build -t:InstallAndroidDependencies -f net10.0-android -p:AcceptAndroidSDKLicenses=True`.
- For Windows: Windows 10 version 1809 or later, the Windows App SDK (bundled with the app), and the .NET 10 runtime on the target machine for framework-dependent deployment.
- An AI endpoint, key and deployment (see the next section).
- A Syncfusion license key. A community license or a trial key works. Without one the controls show a license banner.

## AI configuration

The app works with any chat-completions service that accepts the Azure OpenAI request format. Azure OpenAI is the default.

You need three values:

| Value | Example |
|---|---|
| Endpoint | `https://your-resource.openai.azure.com/openai/v1` |
| API key | The key from your resource |
| Deployment | The model deployment name, for example `gpt-4o-mini` |

The endpoint is the base URL. The app adds `/chat/completions`. It accepts only `https` URLs, except `http` for `localhost` during development.

There are two ways to provide the values.

1. **In the app.** Select **Configure** in the banner on Page 1 (or on the error panel), fill in the three fields and save. The key goes to the platform's secure storage through .NET MAUI `SecureStorage`: the Keychain on iOS and macOS, Keystore-backed encrypted preferences on Android and the Windows data protection API on Windows. The app never shows the saved key again.
2. **Environment variables on Windows and macOS.** Set `AIDISPATCH_ENDPOINT`, `AIDISPATCH_API_KEY` and `AIDISPATCH_DEPLOYMENT` before you start the app. On the first start, if nothing is saved yet, the app copies them into secure storage.

PowerShell example:

```powershell
$env:AIDISPATCH_ENDPOINT   = "https://your-resource.openai.azure.com/openai/v1"
$env:AIDISPATCH_API_KEY    = "<your key>"
$env:AIDISPATCH_DEPLOYMENT = "gpt-4o-mini"
$env:SYNCFUSION_LICENSE_KEY = "<your Syncfusion key>"
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -t:Run -f net10.0-windows10.0.19041.0
```

Never put a key in source code, in a settings file or in a commit. Phones have no process environment, so use the in-app dialog there.

## Build and run

Run these commands from this folder.

```bash
# Run the unit and ViewModel tests (no device or MAUI workload needed)
dotnet test AIDispatchLoadPlanner.Tests/AIDispatchLoadPlanner.Tests.csproj

# Android (needs the MAUI workload, Android SDK and JDK)
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -f net10.0-android
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -f net10.0-android -t:Run

# Windows Release output
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -c Release -f net10.0-windows10.0.19041.0

# Publish a framework-dependent Windows deployment folder
# Copy the complete bin/Release/net10.0-windows10.0.19041.0/win-x64/publish folder to the target PC
dotnet publish AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -c Release -f net10.0-windows10.0.19041.0 --no-self-contained

# iOS and Mac Catalyst (macOS only)
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -f net10.0-ios
dotnet build AIDispatchLoadPlanner/AIDispatchLoadPlanner.csproj -f net10.0-maccatalyst
```

You can also open `AIDispatchLoadPlanner.slnx` in Visual Studio or Visual Studio Code and run the app from there.

## Session lifecycle

`DispatchSessionService` keeps the whole workflow in memory. Nothing is saved to disk, and closing the app discards it.

1. The app loads the seed data into a new session.
2. You can edit packages and vehicles while no plan exists. After a plan exists, the inputs are locked so the plan and its inputs cannot disagree.
3. A validated suggestion creates the plan. Each reassign, reorder and defer is recorded as a pinned change: an edit you made by hand that regeneration and alternative plans must keep.
4. Approval is final. The plan becomes read-only. Approving twice with the same approval ID does nothing the second time.
5. **Create New Plan** asks for confirmation, resets the session to the seed data, clears the filters and returns to Page 1.

## Project structure

```text
AIDispatchLoadPlanner/            The MAUI app
  Models/                         Package, Vehicle, DispatchPlan, alerts, enums, Result
  Services/                       Eligibility, capacity, timing, plan validation, session, navigation, what-if
  Services/Ai/                    AI configuration, request builder, response validator, chat client
  Services/Presentation/          Text, icon and color mapping for each state
  ViewModels/                     AppHost, Intake, Review and Approved ViewModels
  Views/                          Pages, dialogs and shared controls
  Helpers/                        Secure storage, export, license and platform adapters
  Resources/Raw/                  dispatch-seed.json
AIDispatchLoadPlanner.Tests/      xUnit tests that link the pure code, with no MAUI dependency
harness/                          Intent, spec, architecture, plan and task list
```

The code in `Models/`, `Services/` and most of `ViewModels/` has no MAUI dependency, which is why the tests can run on any machine. Code-behind only wires views to ViewModels. It contains no business rules.

## Verification status

What has been checked:

- 368 unit and ViewModel tests pass. They cover eligibility, capacity boundaries, timing, the plan state machine, approval rules, every AI rejection reason, every AI failure kind, all dispatcher actions, the manifest and the export outcomes.
- An earlier Android Debug build produced a signed APK containing `dispatch-seed.json` and the three fonts. The current Windows workload fails in AAPT2 while compiling the generated MAUI Essentials FileProvider resource, so an Android APK was not produced in this verification.
- The Windows Release target builds and `dotnet publish --no-self-contained` produces an executable deployment folder. It has not been run on a Windows device.
- The app code and all XAML also compile against the Syncfusion 35.2.15 packages in a plain `net10.0` build.
- A vulnerability audit of the NuGet packages found nothing.
- Static checks confirm that every color token exists in light and dark themes and that text colors meet WCAG AA contrast.

The first deployment to a device found a start-up crash that none of these checks could see: `StaticResource not found for key IconLabel`. The `App` constructor took the main page as a parameter, so dependency injection built every view before `App.xaml` had loaded the shared styles. The page is now created in `CreateWindow`, after the styles exist, and two tests guard against the same mistake. Expect more problems of this kind until the app has been run on each platform. Build success and unit tests do not prove that a screen loads.

What has not been checked, and needs a person with the right machine:

- Running the app on an Android device or emulator, or running the Windows deployment folder.
- Building on iOS and Mac Catalyst.
- How each screen looks and behaves on a device: list and grid layout, scrolling, the dialog and the sheet, dark mode, touch targets.
- Export and print on a real device.
- Whether the finished screens match the Stitch design. The design page could not be read automatically, so the UI follows the written spec.

`harness/tasks.md` records these items on each task.

## Scope exclusions

The sample does not include live maps, traffic, GPS, navigation, tracking, driver management, package scanning, loading simulation, sign-in, a backend, automatic approval or production fleet execution. It has no dashboards, KPI tiles, charts or chatbot panel.

## Security and privacy

- The AI key lives only in platform secure storage. It is never logged, shown again or written to a file.
- Only `https` endpoints are accepted, plus `http` for `localhost`.
- The Android backup is off, so the stored key is not copied to a cloud backup.
- Package notes go to the AI service as untrusted text. They are cleaned, length-limited and fenced, and the AI answer is accepted only through a strict schema.
- AI text is shown as plain text and is labeled "AI suggestion". It is never used for a figure.
- The only data sent to the AI service is package and vehicle data from the sample. The sample has no personal data.

## Troubleshooting

| Problem | What to do |
|---|---|
| "AI credentials are not configured" | Select **Configure** and enter the endpoint, key and deployment. For Azure OpenAI, use `https://<resource>.openai.azure.com/openai/v1` (a bare `https://<resource>.openai.azure.com` is also normalized automatically). |
| "The suggested plan was rejected" | The answer failed validation and was discarded. Select **Retry**. If it keeps happening, check that the deployment follows the JSON-only instruction. |
| "The planning service returned an error (401)" | The key or the endpoint is wrong. Open **Configure** and enter them again. |
| "The planning service returned an error (404)" | The endpoint path or deployment is wrong. For Azure OpenAI, use the `/openai/v1` endpoint and the exact deployment name shown in Azure. |
| "The planning service returned an error (400)" | The request was rejected by the deployment. The app displays the provider's detail below the error; verify the endpoint uses `/openai/v1` and the deployment supports chat completions and JSON output. |
| "The planning service timed out" | The request did not complete within two minutes. Check connectivity, endpoint reachability and deployment availability, then retry. Visual Studio may show a first-chance `TaskCanceledException`; the sample handles it as a timeout. |
| **Generate Dispatch Plan** is disabled | A package has no eligible vehicle. The message names the package. Edit it or add a vehicle. |
| **Approve Dispatch Plan** is disabled | The hint under the button says how many blocking issues remain. |
| A license banner shows | Set `SYNCFUSION_LICENSE_KEY` before you start the app. |
| Edits are locked on Page 1 | A plan exists. Use **Create New Plan** on Page 3, or start again. |

## Design documents

The `harness/` folder holds the documents this sample was built from: `intent.md` (why), `spec.md` (what), `architecture.md` (how), `plan.md` (phases and risks) and `tasks.md` (the work list and its status).
