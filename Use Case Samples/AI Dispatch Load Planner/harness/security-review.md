# Security review: AI Dispatch Load Planner

Scope: the sample app, its tests and its documents, reviewed against the OWASP Top 10 where it applies to a client-only app. The review is a read of the code and configuration plus automated searches. It is not a penetration test.

Date of review: end of Phase 8 of the build.

## Summary

| Area | Result |
|---|---|
| Secrets in files or history | None found |
| Where the AI key is stored | Platform secure storage only |
| Transport | HTTPS enforced, with `http` allowed only for localhost |
| Prompt injection | Mitigated by cleaning, length limits, fencing and a strict response schema |
| Logging | The key is never logged. Debug logging is on only in Debug builds |
| Platform settings | Two problems found and fixed (see Findings) |
| Dependencies | `dotnet list package --vulnerable --include-transitive` reported no vulnerable packages for the app and the test project (checked on the `net10.0` build) |

## What was checked and how

1. **Secrets.** A search of the sample's source, XAML, JSON, Markdown, project and plist files for key-shaped strings (`sk-...`, `AKIA...`, private key headers, bearer tokens, `api-key = "..."`) found nothing. A search of the git history for the sample found nothing.
2. **Key handling.** `AiConfigurationService` writes the key through `ISecretStore`, which the app implements with `SecureStorage`. The key is read only inside `AzureOpenAIChatClient` to build the `api-key` header. The configuration dialog clears the key field after saving and never reads the stored key back into the form. A test confirms that an HTTP error message does not contain the key.
3. **Endpoint.** `IsAllowedEndpoint` accepts `https` and accepts `http` only for loopback and `localhost`. Tests cover both. Android also sets `usesCleartextTraffic="false"`.
4. **Untrusted text.** Package notes and handling notes are free text from the user. `TextSanitizer` removes control characters and the fence markers, caps the length at 200 characters and wraps the text in markers. The system prompt tells the model to treat it as data. AI output is accepted only through `SuggestedPlanValidator`, which rejects unknown IDs, ineligible vehicles, changed pinned items and long text.
5. **AI output as display text.** Considerations and explanations are shown in plain `Label` controls, not in web views, so markup in a response cannot run. They carry an "AI suggestion" label and never feed a calculation.
6. **AI authority.** The planning service returns a result. It never touches the session. Only a dispatcher action calls `ApplySuggestion`. The approval path needs the dispatcher to tick the review box and press Approve, and `ValidateForApproval` runs again at the moment of approval.
7. **Duplicate submit.** `Approve` takes an approval ID. A second call with the same ID changes nothing, and a different ID on an approved plan is refused.
8. **Logging.** The only logging call is `AddDebug()` inside `#if DEBUG`. No code writes request bodies, responses or the key.
9. **Files.** Export writes to the app cache directory and shares the file. It does not read user-chosen paths.

## Findings

| # | Finding | Severity | Status |
|---|---|---|---|
| 1 | The Android manifest, copied from a sibling sample, had `android:allowBackup="true"`. Encrypted preferences that hold the key could be copied into a backup and cannot be restored on another device. | Medium | Fixed: `allowBackup="false"` |
| 2 | The Mac Catalyst entitlements had no keychain access group, so `SecureStorage` would fail on that platform and a developer might be tempted to store the key another way. | Medium | Fixed: `keychain-access-groups` added |
| 3 | The environment-variable import (`ImportFromEnvironmentAsync`) was written and tested, but nothing called it, so the documented setup did not work. | Low (function) | Fixed: called at startup on Windows and Mac Catalyst only |
| 4 | The loading overlay uses a fixed `#66000000` scrim instead of a theme token. | None | Accepted: a neutral dark scrim is correct in both themes |

## Residual risks and notes

- **A key in an environment variable is visible to the user's other processes.** That is acceptable for the development convenience it serves. The README tells people to use the in-app dialog on phones and warns against committing keys.
- **The AI provider sees package and vehicle data.** The sample data is invented and has no personal data. A real deployment needs a data-processing review.
- **No certificate pinning.** The app trusts the platform's certificate store, which is normal for this kind of sample.
- **`SecureStorage` on Windows** protects values with the Windows data protection API for the current user. It does not protect against other code running as that user.
- **The dependency audit covered the `net10.0` build only.** Platform-specific packages (Android, iOS, Windows) were not restored here. Run `dotnet list package --vulnerable --include-transitive` on a machine that can restore them before you publish.
- **Not reviewed:** behavior on real devices, the Android Keystore fallback when the screen lock changes, and the Syncfusion packages' own supply chain.
