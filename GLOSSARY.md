# BaboJUPulse domain language

The shared vocabulary for BaboJUPulse's product domain. These terms describe intended product concepts; they are not evidence that a capability is implemented. General programming concepts and module-design terms stay out of this glossary; see [Architecture](docs/architecture.md). The operating rules for using and maintaining this language are in [Domain guidance](docs/agents/domain.md).

Use the bold term as the canonical name. The `_Avoid_` list names synonyms that would otherwise fragment specifications, code, tests, and reviews.

## Monitoring

**Metric**:
A system resource that BaboJUPulse can report, such as CPU utilization, RAM usage, GPU utilization, dedicated or shared GPU memory, or a temperature.
_Avoid_: statistic, sensor reading, counter

**Metric Sample**:
A reading of one **Metric** at a point in time, including whether the reading was available and when it was observed. The observation time is when the value was obtained, not when a later refresh was attempted; a retained last successful sample is stale and keeps its original observation time.
_Avoid_: data point, measurement, value

**Availability**:
Whether a **Metric** or provider field can be read in the current environment. An unavailable reading is not zero; unsupported hardware or capability and a temporary read failure are both unavailable but remain distinguishable.
_Avoid_: null value, missing value

**Freshness**:
How current a **Metric Sample** or **Quota Snapshot** is, expressed through its observation or synchronization time. **Availability** and **Freshness** are distinct, and a later refresh attempt does not make a retained sample fresh. A **Metric Sample** that has not been replaced within its bounded freshness age is stale; expiry does not change its availability, fabricate a failed acquisition, or replace its original observation time.
_Avoid_: staleness, age

**Local Receipt**:
The local time at which BaboJUPulse's forwarding helper accepted a passive payload. A **Local Receipt** is not a backend observation time, and a value received again is not necessarily a new backend sample.
_Avoid_: source time, sample time, observation time

**Value-Content Receipt**:
The local time at which the allowlisted value content last changed in a passive snapshot. Identical repeated receipts preserve the original **Value-Content Receipt** time and may advance only the **Local Receipt** time. It is the conservative value age for a passive source, not a proven backend sample time.
_Avoid_: server time, observation time, fresh receipt

**Capture Generation**:
A random identifier created for one passive local capture enrollment. It routes a forwarding helper to the intended enrollment and prevents an old command or a late writer from writing into a removed or different enrollment. It is routing metadata, not a secret or an authentication proof.
_Avoid_: session ID, account ID, context hash

**Local Producer Marker**:
An opaque, enrollment-scoped value derived from a passive source's documented conversation or session identifier and stored instead of the raw identifier. It distinguishes local conversation writers for ordering and ambiguity decisions. It is local routing evidence, not verified account identity, a secret, or proof that two conversations share a subscription. A provider may additionally require an account-context marker before it adopts any value.
_Avoid_: account identity, user ID, verified producer

**Local Identity Comparison Marker**:
An opaque, enrollment-scoped keyed comparison of a passive source's documented account email. The raw email is held transiently and never persisted or logged. The marker is used only to confirm that a receipt names the intended local account context; it is not verified subscription, workspace, or organization identity, a secret, or an authentication proof.
_Avoid_: verified email, account identity, account hash

**GPU Adapter**:
A graphics adapter reported for the current Windows session. Its identity is session-local and is not persisted across sessions. The adapter description is only a label.
_Avoid_: GPU, graphics card, hardware ID

**GPU Utilization**:
A **Metric** that estimates how busy a **GPU Adapter** is from the busiest physical engine rather than from an average or a sum of different engines. It is not a per-process utilization and is not guaranteed to match another monitoring tool exactly.
_Avoid_: GPU usage, GPU load

**Dedicated GPU Memory**:
Memory reserved for a **GPU Adapter** separately from shared system memory. Its capacity is not overall GPU memory utilization, especially on an integrated adapter.
_Avoid_: VRAM, video RAM, GPU memory

**Shared GPU Memory**:
System memory used by a **GPU Adapter** in addition to dedicated GPU memory. It is a distinct quantity and is never added to dedicated GPU memory to produce a combined percentage.
_Avoid_: system VRAM, shared VRAM

## Subscriptions

**Provider**:
An external service that offers an AI coding subscription whose quota BaboJUPulse can monitor, such as Claude Code, Codex, Antigravity, or OpenCode Go.
_Avoid_: vendor, service, integration, adapter

**Account**:
A provider subscription identity configured in BaboJUPulse. One **Provider** may have multiple **Accounts**, and an **Account** is not a Windows user account.
_Avoid_: user, login, profile, credential

**Account Alias**:
A user-chosen display name for an **Account**. It is a label, not an identity or a credential, and duplicate aliases never select or route an **Account**.
_Avoid_: nickname, display name, username

**Account Collection**:
The local set of configured **Accounts**, stored as one versioned non-secret configuration. Each record carries its own **QuotaAccountId**, and the collection is not a provider account or a cross-provider quota total.
_Avoid_: account list, profile set, account group

**QuotaAccountId**:
The local opaque identifier assigned to one **Account** record. It names that record for selection, lifecycle commands, publication, and cleanup. It is not a provider user, workspace, subscription, alias, or credential identifier.
_Avoid_: account ID, user ID, stable account

**Enrollment Reservation**:
A temporary shared boundary that applies the current provider-local enrollment policy before provider work. It permits additional Codex, OpenCode Go, and Claude Code **Accounts** with distinct local contexts and prevents a second Antigravity Account. It includes disabled and cleanup-incomplete records; it is not a provider-side entitlement or a permanent schema limit.
_Avoid_: lock, quota, slot

**Read-Only Recovery**:
An explicit **Account Collection** state in which at least one record is invalid, duplicated, conflicting, or cannot be attributed unambiguously. In that state BaboJUPulse does not read, clean up, or rewrite any record, because doing so could act on another **Account**'s ownership. It is not a silent repair or an empty collection.
_Avoid_: corrupt state, repair mode, quarantine fallback

**User-Supplied Key**:
A provider credential entered locally by the user and owned by BaboJUPulse for one **Account**. It is not the **Account** identity, and possession of a key does not prove a provider workspace or subscription identity.
_Avoid_: token, secret, API key

**Key-Bound Enrollment**:
An **Account** enrollment whose local binding is the **User-Supplied Key** and a keyed fingerprint rather than a provider-verified subscription identity. It creates a fresh local account identity and treats the **Account Alias** as an unverified label.
_Avoid_: verified account, workspace binding

**Passive Capture Context**:
An explicitly enrolled local configuration context that supplies provider data without a provider request. It is not a verified subscription identity, and a path, alias, session identifier, current authentication status, or forwarding marker cannot prove which identity produced a value.
_Avoid_: verified account, session account, profile identity

**Manual Quota Acquisition**:
A quota read for an **Account** that proceeds only from an explicit user action on that **Account** and never from startup, enrollment, a schedule, a popup, a notification, freshness or reset expiry, backoff, or another provider's action. One action admits at most one attempt, with no confirmation dialog, stored or repeated consent, retry, fallback, or queue. It is not an automatic polling policy.
_Avoid_: auto refresh, background refresh, live polling

**Unverified Current CLI Sign-in Context**:
An Antigravity **Account** context whose values come from the current Windows CLI sign-in and whose subscription identity BaboJUPulse cannot verify. The **Account Alias** is only a label, a same-session login switch is not detectable, and a value is never reused across restart, rebind, removal, or re-enrollment.
_Avoid_: verified account, current user account, CLI identity

**Declared Configuration Context**:
An existing local directory that the user explicitly names for one Claude Code **Account** and uses as that Account's `CLAUDE_CONFIG_DIR`. BaboJUPulse uses it as a routing declaration and collision guard. Enrollment and refresh do not read the directory's settings, credentials, or contents. While the setup screen is open, a bounded read-only setup check may inspect only the top-level `statusLine` in that directory's `settings.json` and never writes the file. The directory does not prove a distinct login or subscription.
_Avoid_: verified profile, account directory identity, login proof

**Quota**:
The subscription capacity that a **Provider** makes available to an **Account**, in the units that provider defines. Where the provider reports a **Quota Window**, quota is associated with that window.
_Avoid_: credits, balance, limit, usage

**Quota Window**:
A provider-defined period over which a **Quota** is measured, consumed, or reset. Providers do not necessarily use the same windows.
_Avoid_: billing cycle, period, bucket

**Quota Snapshot**:
The observed quota state of one **Account** at a point in time. It may include one or more **Quota Windows**, available **Quota Resets**, and the time of the last successful synchronization; a field that the provider does not expose is explicitly unavailable rather than zero.
_Avoid_: quota, usage record, response

**Quota Reset**:
The point at which a **Provider** makes some **Quota** available again for an **Account**. A reset follows provider-specific window or grant semantics; do not assume a universal schedule.
_Avoid_: refresh, renewal, rollover

**Banked Reset**:
A **Quota Reset** that a **Provider** has made available for later use rather than applying it immediately. Whether it belongs to a particular **Quota Window**, and when it expires, is provider-specific and not yet established uniformly.
_Avoid_: saved reset, reset credit, reset token

**Quota Event**:
A change in an **Account**'s quota state that may be worth telling the user about, such as a **Quota Reset** becoming available or a threshold being crossed.
_Avoid_: alert, notification

## Surfaces

**Display Preferences**:
The local, non-secret record that orders configured **Accounts** by local **QuotaAccountId** for presentation. Its versioned file also retains a validated metric section for compatibility, but **Tray Popup** metric presentation is fixed and those stored metric flags do not change visibility or ordering. It is separate from the **Account Collection** and does not change sampling, provider behavior, account records, or credentials.
_Avoid_: settings profile, dashboard layout, account configuration

**Startup Registration**:
The local, opt-in record that starts BaboJUPulse at Windows sign-in for the current user. It is one product-owned current-user Run value containing the quoted absolute local drive-letter apphost path. It is source-of-truth state, but a matching value means registered, not that Windows will actually launch the application: Windows may delay or disable startup apps. It is separate from **Display Preferences** and the **Account Collection**.
_Avoid_: autostart toggle, launch-on-boot, startup preference

**Notification Preferences**:
The local, opt-in, non-secret choice to receive **Resource Alerts** and **Quota Alerts**, including bounded alert and clear thresholds. It is off by default, separate from **Display Preferences**, **Startup Registration**, and the **Account Collection**, and never changes sampling, provider access, account records, or credentials.
_Avoid_: alert settings, toast settings, notification configuration

**Resource Alert**:
A local notification that a supported resource **Metric** stayed at or above a high threshold for sustained fresh samples. It is an observation with no remediation, never uses shared GPU memory or temperature, and is not a hardware or medical safety limit.
_Avoid_: warning, critical alert, threshold alarm

**Quota Alert**:
A local notification that a valid percentage **Quota Window** is at or below a low-remaining threshold, or that a fresh comparable observation established a recovery above the clear threshold. It is an observation, not a guaranteed **Quota Reset** or **Banked Reset**.
_Avoid_: low-usage warning, reset notice

**Taskbar Readout**:
The persistent information display that BaboJUPulse attaches to the Windows taskbar and keeps visible while the application runs.
_Avoid_: taskbar widget, deskband, toolbar

**Tray Icon**:
The notification-area icon that represents BaboJUPulse and opens the **Tray Popup**.
_Avoid_: system tray icon, notification icon

**Tray Popup**:
The compact detail surface opened from the **Tray Icon**. It is not a main window or a dashboard.
_Avoid_: tray window, flyout, dashboard

## Relationships

- A **Metric** produces a sequence of **Metric Samples**. Each sample carries its own **Availability**, **Freshness**, and observation time.
- A failed current read does not become a fabricated value or a refreshed timestamp. If a last successful **Metric Sample** is retained, it is presented as stale with its original observation time. A sample that exceeds its freshness age is likewise presented as stale without becoming an unavailable or failed reading.
- GPU utilization, dedicated GPU memory, and shared GPU memory are **Metrics** associated with a **GPU Adapter**. They keep independent **Availability** and **Freshness** even when one acquisition produces them together.
- **Dedicated GPU Memory** and **Shared GPU Memory** are separate quantities. Their bytes are separate, and only dedicated memory has a capacity that can support a percentage.
- A **GPU Adapter** identity is session-local. It is not a stable identity across sessions and does not select a default adapter when more than one hardware adapter is present.
- An **Account** belongs to one **Provider**. A **Provider** may have zero, one, or many **Accounts**. The current product stage permits multiple Codex, OpenCode Go, and Claude Code Accounts with distinct local contexts, and at most one Antigravity Account across manual and legacy passive modes, including disabled and cleanup-incomplete records; the **Account Collection** schema itself does not require that limit.
- An **Account Collection** contains zero or more **Accounts**, each identified by a **QuotaAccountId**. The collection is not a **Quota Snapshot** and is not a cross-provider aggregate.
- An **Enrollment Reservation** applies the provider-local policy for the current stage. An existing disabled or cleanup-incomplete Antigravity Account prevents a second Antigravity Account across manual and legacy passive modes; Claude Code, Codex, and OpenCode Go may reserve another Account with a distinct local context while total capacity remains.
- A **Declared Configuration Context** belongs to one Claude Code **Account** and must resolve to a distinct local directory. A legacy Claude Code **Account** without one remains usable only while it is the sole Claude Code Account; adding a sibling requires explicit removal and re-enrollment. A missing or colliding context is an **Account**-local failure, not **Read-Only Recovery**.
- A **Read-Only Recovery** collection may be inspected but not mutated. Its records do not authorize provider reads, credential deletion, capture cleanup, or the adoption of an **Account**. Recovery never guesses ownership.
- A **Key-Bound Enrollment** creates a new **Account** and never deduplicates keys or infers that two keys belong to the same provider workspace.
- A **Passive Capture Context** creates a **Capture Generation**, a **Local Receipt** flow, and may create a **Local Identity Comparison Marker** and one selected **Local Producer Marker** for one **Account**. It does not establish a verified provider identity, and an old or different generation is never adopted.
- A Claude Code **Passive Capture Context** may also carry one **Declared Configuration Context**. Distinct directories are local routing declarations, not proof of distinct subscriptions; a copied command, broadcast wrapper, shared credential, project or managed status line, or same-directory login change can defeat the intended routing. A same-user process can replace or repoint the directory after the collision check.
- A **Local Identity Comparison Marker** gates adoption of any value from its **Passive Capture Context**. A different marker is an account mismatch and never silently rebinds. A matching **Local Producer Marker** may hand off producer selection when it reports the retained value; a different value from a different producer is ambiguous rather than current.
- A **Local Producer Marker** is conversation-scoped, not account-scoped. Ordinary conversation rollover is not an account change and does not require re-enrollment; a changed value that cannot be attributed to the selected producer stays ambiguous.
- A **Manual Quota Acquisition** is admitted only by an explicit action on one **Account** and produces at most one observation. No startup, enrollment, schedule, popup, notification, expiry, backoff, or sibling-provider path may invoke it, and no attempt is retried or queued. Enrollment consent for the selected executable is not asked again.
- An **Unverified Current CLI Sign-in Context** produces an in-memory observation only. It is not merged with a **Passive Capture Context**, is not treated as a verified **Account** identity, and does not remain current across restart, disable and enable, removal, re-enrollment, or context replacement.
- An **Account** has zero or more **Quota Snapshots** over time. A **Quota Snapshot** describes exactly one **Account**.
- A **Quota Snapshot** may report zero, one, or many **Quota Windows**, and zero or more **Banked Resets**. Do not infer that every account has a quota or that every provider uses windows.
- A **Quota Reset** and a **Banked Reset** may affect quota reported through a **Quota Window**, but the exact relationship is provider-specific.
- **Display Preferences** order **Accounts** for presentation only; their historical metric section is validated for compatibility but does not control fixed **Tray Popup** metric presentation or ordering. They never change **Metric Sample** collection, **Account** identity, or provider authorization.
- A **Startup Registration** is off by default and changes only through an explicit user action. It never changes **Display Preferences**, an **Account** record, a credential, or provider behavior.
- A **Notification Preference** is off by default and changes only through an explicit user action. It never changes sampling cadence, **Display Preferences**, a **Quota Snapshot**, an **Account** record, a credential, or provider authorization.
- A **Resource Alert** observes current fresh **Metric Samples** only. It does not treat a retained stale sample, a failed or unsupported reading, or elapsed wall time alone as sustained high use, and it excludes **Shared GPU Memory** and temperature.
- A **Quota Alert** observes only a valid current percentage **Quota Window** from an enabled, unsuspended, Ready **Quota Snapshot**. It does not call a provider, infer a **Quota Reset** from elapsed time, or guarantee that a **Quota Reset** or **Banked Reset** occurred. An **Unverified Current CLI Sign-in Context** is not eligible until a stable identity exists.
- A registered **Startup Registration** is not proof of effective launch. Windows, the user, or policy may delay or disable it, and BaboJUPulse does not override a documented Windows startup control.
- A moved, copied, or upgraded executable can leave a **Startup Registration** stale. Repair or removal is explicit; it is never rewritten merely because the application starts.
- A **Taskbar Readout** presents selected **Metrics**. Whether it also presents subscription quota is not established.
- A **Tray Popup** is opened from the **Tray Icon** and is intended to present detail such as **Metric Samples** and **Quota Snapshots**.

## Unresolved language

These points remain open. Do not resolve them by assumption in a specification, implementation, test, or review.

- **Banked-reset ownership.** A banked reset may be independent of every quota window, tied to one window, or modeled differently by different providers. The glossary does not choose.
- **Provider capability uniformity.** Providers may not expose a quota, a reset time, quota windows, banked resets, or a synchronization time. Missing fields stay explicitly unavailable.
- **Quota units.** Quota is expressed in provider-defined units. A shared percentage or currency is not established.
- **"Usage."** The word can mean consumed capacity or remaining capacity. Prefer **Quota** plus an explicit direction instead of the bare word.
- **Taskbar quota display.** Product scope describes a taskbar readout for selected metrics and a tray popup for detail. A taskbar quota readout is not established.
- **Account identity.** How an account is identified, authenticated, and stored is an architecture and security decision, not a settled domain relationship.
- **Antigravity manual-source identity.** The current CLI sign-in is not verified. A stable identity that would support quota alerting, attribution, or safe concurrent sessions is unresolved.
- **GPU selection and aggregation.** How to select or combine multiple **GPU Adapters**, and how to handle multiple physical nodes, is not established. The initial GPU decision supports one hardware adapter and one physical node.
- **GPU temperature.** A GPU temperature **Metric** and its relationship to a **GPU Adapter** remain unresolved until a source decision exists.
- **Shared GPU memory percentage.** Shared GPU memory is a byte quantity with no established denominator or percentage.
- **Packaged startup migration.** The current-user Run registration applies to the unpackaged Alpha. A packaged StartupTask migration, installer behavior, and update-channel interaction are not established.

## Maintaining this glossary

Update the glossary when a domain concept is established or changes. Keep definitions short, keep implementation detail out, and record unresolved relationships instead of inventing them. See [Domain guidance](docs/agents/domain.md) for when a term is ready to enter this file and when a decision needs an ADR or maintainer input.
