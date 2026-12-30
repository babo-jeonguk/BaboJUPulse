# Windows checks for account enrollment

Use synthetic or disposable fixtures. Live sign-ins, keys and CLI calls require the authorization in `docs/validation/providers.md`. Record results separately for native keyboard input, Narrator, high contrast, DPI, clipboard and focus.

## Local discovery

- [ ] Verify enrollment discovery on Windows with synthetic or disposable local fixtures only: confirm Codex executable, Claude Code configuration directory, and Antigravity executable fields can receive one unique local candidate for confirmation, multiple candidates require explicit choice, and zero, partial, inaccessible, network, reparse, wrapper, current-directory alias, duplicate physical-directory, or unavailable-identity results stay incomplete/manual with Browse.
- [ ] Confirm current-directory and PATH directory aliases resolve by physical directory identity, Codex home and OpenCode Go key never receive discovery, Claude Code distinct-directory rejection still applies, manual edits or Browse are never overwritten by a late result, switching providers, cancellation, switching away, and closing suppress late updates, changing a target clears consent until re-confirmed, and in Add Codex changing or clearing Codex home via typing or Browse also clears consent while Rebind remains unchanged.
- [ ] Do not launch candidates or read credentials/settings during discovery checks.

## Window and provider selection

- [ ] Verify the one-window Add account flow on Windows: open Add account from the **Tray Popup** and confirm one centered tray-themed single-column window appears on the original owner monitor at 100/125/150/200% DPI, on secondary and negative-origin monitors, and on constrained/short work areas inside the 12-DIP margins.
- [ ] Drag the window to another position, then change DPI. The window stays within the work area without snapping back.
- [ ] Confirm scrolling reaches every control and footer action, no horizontal scrollbar appears, and light, dark, and high-contrast themes use semantic dynamic brushes.
- [ ] Confirm the header is the neutral "Add account" title with close affordance, the body scrolls vertically, and a fixed compact footer shows readiness/error plus Cancel and Add account.
- [ ] There is no provider-count screen, Back/Continue step, side rail, duplicate facts rail, or repeated provider overview.
- [ ] Confirm four stable single-select icon tiles remain visible in fixed order Codex, Claude Code, OpenCode Go, Antigravity with full visible names.
- [ ] Provider tiles fit one row when space permits and wrap in order on narrow displays without clipping names.
- [ ] Verify selected state has a persistent outline and check/selected marker, hover changes surface subtly, keyboard focus has a separate visible ring even on the selected item, and disabled state is visually distinct icon/text plus persistent visible reason text exported as HelpText.
- [ ] Narrator/UI Automation exposes full display name as accessible name, native selected state, native disabled state, and the reason.
- [ ] Confirm disabled providers cannot become selected by mouse, keyboard, or UI Automation, remain discoverable in browse mode, and inactive items do not trap focus.
- [ ] Confirm initial selection is the first enabled option or none.
- [ ] Arrow keys/Home/End navigate only selectable tiles while focus stays in the selector, Tab moves into the active editor fields, and Space or Enter on a tile never submits the form.
- [ ] Confirm occupied Antigravity is visible and disabled as Already added whether the existing record is active, disabled, saved by an earlier version, or cleanup-incomplete.
- [ ] Confirm a read-only recovery snapshot disables all four tiles with the existing collection recovery notice visible and preserved in the tray notice rather than misreporting limits.
- [ ] Confirm a 32-account full collection shows the global limit reason while retaining Antigravity Already added when applicable.
- [ ] Remove the existing Antigravity record through the normal Account action and reopen Add account to confirm the tile becomes selectable again with a fresh form.

## Details and consent

- [ ] In the shared collapsed Details disclosure verify at most five icon, label, and value rows per provider with bounded scroll, a visible chevron, a "Scroll for more" hint only on overflow, and focus restored to the header on collapse.
- [ ] Verify compact provider forms have no repeated Account card headings, Required/Optional chips, or routine per-field hints.
- [ ] Labels state required/optional semantics and accessible HelpText stays present.
- [ ] Confirm essential notices are visible before Add: the one-sentence consent for every provider, the Codex home constraint for additional accounts, OpenCode Go "Workspace not verified" with a masked key, and Antigravity "Manual Refresh only, no alerts" with "Current CLI sign-in not verified".
- [ ] Exercise keyboard and screen-reader form use: required-field and consent validation shows the critical-red error callout only for real errors, hides it by default, focuses the offending field, announces politely without revealing secrets, and keeps real status/readiness visible in the footer (Resolve error, Complete required fields, Consent required, Ready to add) with Add account disabled until valid.
- [ ] Initial validation remains authoritative when confirming.

## Switching providers and clearing secrets

- [ ] Switch provider A to B and back to A and confirm the outgoing draft, validation state, candidates, consent, and OpenCode Go PasswordBox key are discarded and each re-entry starts with clean fields and unchecked consent.
- [ ] Verify the same selected provider click is a no-op and switching does not write an Account or credential.
- [ ] Confirm changing a discovery target, Browse selection, manual edit, prefill, or Codex home edit/clear clears previously checked consent.
- [ ] Late discovery/Browse/focus callbacks after switching, edits, or close are inert.
- [ ] Only a unique match from a complete search fills an untouched field. Require selection for multiple candidates and allow Browse after an incomplete search.
- [ ] Verify the OpenCode Go key stays masked and readiness checks never copy it to a string draft. Confirm through code review or instrumentation that transfer clears the PasswordBox and zeroes the UTF-8 buffer after the awaited manager call. Closing WPF alone cannot establish memory clearing.
- [ ] Changing the key clears consent. A consumed key must be re-entered with new consent after an error.

## Submission and cancellation

- [ ] Confirm Cancel, X, Escape, Alt+F4, and shutdown before admission write nothing and clear drafts.
- [ ] Repeated Escape and header drag guards still work.
- [ ] Confirm duplicate Add clicks or Enter activate at most one submission.
- [ ] Changing availability while confirming (selected provider becomes ineligible, read-only collection, full limit, reservation conflict) announces why, invalidates the old editor, selects a fresh enabled fallback form or shows no form, and never submits a fallback provider.
- [ ] Once an operation is admitted, confirm Cancel/X/Escape/Alt+F4 defers closing with "Adding account…" until settlement without freeing/reverting state or claiming rollback.
- [ ] A failure or cleanup-incomplete recovery state remains visible for acknowledgement while a committed success closes, and shutdown still awaits operation cleanup without late UI or claiming to prevent an already committed write.
- [ ] Confirm failure shows actionable sanitized inline feedback without a duplicate tray message box and only allows a fresh explicit attempt after refreshed eligibility.
- [ ] Confirm cleanup-incomplete or read-only failure reloads authoritative state and shows recovery guidance without auto-retry or automatic removal.
- [ ] Verify that success closes the same window with no separate success popup for every provider.
- [ ] For Claude Code, verify that the window shows `Adding account…` while the folder is read, that a folder without a sign-in, an unavailable folder, a folder of another Account, and a missing `claude.exe` each show their own sentence and add nothing, and that a corrected attempt works in the same window.

## Rebind and key replacement

- [ ] With separate explicit authorization only, verify standalone Rebind has no provider selector/Back/discovery, keeps read-only account/executable/home/alias prefill, distinct fresh rebind consent, Rebind primary text, unchanged account ID, and failure semantics.
- [ ] Verify OpenCode Replace key first asks explicit destructive confirmation including that BaboJUPulse never revokes the provider-side key, removes the selected account before showing fixed OpenCode key enrollment with fresh consent and no provider switching, stops on unsuccessful or cleanup-incomplete removal, and canceling after removal does not recreate or restore the account.

## Manual refresh

- [ ] Confirm a row Refresh starts from one activation with no confirmation dialog and is disabled rather than showing a message when not admitted.
- [ ] The admitted row pins its status and meters, shows `Refreshing` and then the result despite hover or keyboard focus, keeps focus on the row, and clears the pin on the next pointer entry or key press without the activating key-up clearing it.
- [ ] A disabled Refresh shows `Try again later` only when waiting helps, otherwise `Refresh quota`.
- [ ] An explicit-manual executable rejection shows `Re-add account`, and Refreshing or a newer failure wins over Stale with matching tone.
- [ ] For manual Antigravity, Add records consent to the selected executable.
- [ ] Adding Antigravity neither starts a read nor enables background polling.
