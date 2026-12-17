# Architecture

ReStart is a WPF desktop launcher. It owns its layout, search and live-tile protocol; it does not replace Explorer binaries.

## Components

| Project | Responsibility |
| --- | --- |
| `ReStart.Core` | Models, tile/group geometry, layout mutations, search, localization, persistence, release parsing and input state |
| `ReStart.App` | WPF views, shell catalog/commands, hooks, tray, settings, update checks and worker/browser lifetime and Tile Studio |
| `ReStart.TileHost` | Jint worker exchanging bounded JSON messages |
| `ReStart.Core.Tests` | Domain invariants, persistence recovery, update feeds and isolated Windows integration tests |
| `scripts` / `.github` | Native fixtures, portable packages, CI and releases |

Most Core logic is independent of WPF. Windows-only synchronization and test-linked services declare their platform requirements.

## Source organization

The project roots keep entry points, project configuration and global imports. Feature code lives with its responsibility:

| Location | Contents |
| --- | --- |
| `ReStart.Core/Apps`, `Search` | Catalog identities, pinning/activity models, app matching and indexed-query construction |
| `ReStart.Core/Layout` | Tile/group models, geometry, folder expansion, editing, history, persistence and migration |
| `ReStart.Core/Configuration`, `Appearance`, `Localization` | Preferences, palettes and translated text; locale JSON remains in `Locales` |
| `ReStart.Core/LiveTiles`, `Updates`, `Windows` | Bounded tile/data contracts, public release parsing, input state and current-user instance/IPC coordination |
| `ReStart.Core/Diagnostics`, `ReStart.App/Lifecycle` | Whitelist-only shareable reports; update-specific startup, handoff and acknowledgment before normal shell integration |
| `ReStart.App/Views` | `Start`, `Settings`, `Startup` and `Dialogs`; each XAML/code-behind pair stays together |
| `ReStart.App/Controls`, `Resources`, `Localization` | Reusable WPF controls, themed dictionaries and the localization markup extension |
| `ReStart.App/Services` | `Catalog`, `Search`, `Shell`, `LiveTiles` and `Configuration`; native calls and process effects live here |
| `ReStart.App/Diagnostics` | Native verification partials and isolated `Documentation` rendering; these are not UI feature services |
| `tests/ReStart.Core.Tests` | Matching feature folders, including explicit Windows process/integration coverage |

Shared model declarations have individual files, including `AppEntry`, `Tile`, `Preferences` and `LayoutDocument`. Existing namespaces and serialized types are preserved. Folder placement helps navigation; shared-state partials still belong to one class, and the ownership boundaries below remain the guide for extracting services. The architecture guard prevents feature files from accumulating in the project roots again.

```mermaid
flowchart LR
    UI[ReStart.App: WPF orchestration] --> Core[ReStart.Core: models, plans, contracts]
    UI --> Windows[App Services: Shell, hooks, index, credentials]
    UI -->|bounded JSON pipes| Host[ReStart.TileHost: JavaScript evaluation]
    Host --> Core
```

The App-to-TileHost project reference is a **build dependency only** (`ReferenceOutputAssembly=false`); the UI never invokes the worker's Jint engine in-process. Core references neither UI nor worker. The existing test project also links selected Windows services for process-level checks; these are explicitly Windows-gated rather than evidence that all tests are portable.

The native Jump List adapter launches the same executable with `--jump-list-worker`, before single-instance registration, layout access, hooks or tray startup. Strict bounded stdin/stdout messages contain an AppUserModelID, operation and opaque item key (or explicit document path for pinning), never caller-supplied executable/arguments. The worker rereads native metadata before invoking the selected action. Two workers can run concurrently; menu closure cancels pending reads. Crashes, invalid replies and timeouts leave ordinary menus available. The parent terminates only its own helper, preserving any launched application. An independent worker watchdog bounds native calls even if the parent crashes. This helper provides fault containment and runs with normal user permissions. See [context menus](context-menus.md#application-tasks-and-windows-pins).

## Ownership and change boundaries

| State / effect | Owner | Boundary |
| --- | --- | --- |
| Persistent layout and preferences | `LayoutDocument` / `LayoutStore` | Atomic writes and schema migration; WPF geometry is never persisted |
| Portable updates | Core package/download/transaction code and App `PortableUpdates` | Fixed download source, inventory-owned replacements, separate helper lifetime, durable rollback and startup acknowledgment; no user-file enumeration |
| Placement, folder and batch plans | Core planning types | Calculate from snapshots; preview and commit share results; cancellation does not mutate ownership |
| Selection, popup/focus and drag lifetime | MainWindow interaction partials | Dispatcher-owned; callbacks revalidate visibility and current generation |
| Search request lifetime | MainWindow search orchestration | Immediate apps/settings, debounced indexed files, cancellation and stale-query rejection; Windows COM remains in a service |
| Catalog and icons | `AppCatalog` | Dedicated STA enumeration; completed snapshots and frozen images cross to UI |
| Catalog snapshot | `CatalogSnapshotStore` / `MainWindow.Catalog` | One small local file with the last enumerated catalog, shown at once on the next start while Windows is enumerated again. Rewritten only when the catalog changed, discarded on a language or Windows build change or when unreadable; the live enumeration always replaces it |
| Launch and Jump List effects | `AppShellCommands` / `AppJumpLists` / `NativeJumpBroker` | Canonical verbs and public history APIs; undocumented task/pin ABI is isolated in a bounded helper, and translated menu text is never evaluated |
| Optional app activity | `AppActivity` / App persistence | Bounded local state; separate from exported layout and Windows document history |
| Existing Windows app usage | `WindowsUsageHistory` | Opt-in, exact installed identities only; read-only UserAssist observations remain in memory and respect Windows tracking policy |
| Windows settings and advanced file queries | `WindowsSettingsCatalog` / `WindowsSearchQuery` | OS labels and allowlisted actions; native AQS on an owned STA with a fixed local index, columns and result limit |
| Windows app tile compatibility | `LegacyNotificationStore` / `LegacyTileAssets` / `LegacyTileView` | Opt-in read-only SQLite queries for visible pinned package identities; inert bounded XML and approved local raster assets, no toast rows or script access |
| Script processes and data reads | App worker pool / data services | Parent owns cancellation, limits and process lifetime; worker sees bounded snapshots |
| Documentation images | Dedicated render entry point | English curated fixtures, no visible windows or real settings; matched installed icons, not an exported app inventory |

`MainWindow` is still a substantial WPF coordinator. Its partial files are **not** separate architectural modules: they share private state. Keep pure layout rules in Core and new native effects in services. The next extractions are explicit:

1. Move catalog/startup orchestration into a lifetime-owned coordinator once its cancellation and typeahead contracts can move together; retain native focus at the window boundary.
2. Extract a search session with immutable categorized results and injectable providers, keeping WPF row focus/selection rendering in the view. Preserve identity across late results.
3. `LiveTileSessions` now owns runtime state, retry budgets, frames, data readers, slideshow snapshots and worker disposal. The window still applies WPF frames and routes visibility/input; extracting those remaining presentation concerns is separate work.
4. Split native services into a Windows adapter project when another frontend or independent integration tests justify it; do not move Shell dependencies into Core.

Each extraction must retain the existing native startup, focus, drag, folder, history and script regression checks. A complete MVVM rewrite or a new plugin system is not part of this change. This is a migration plan grounded in the present code, not a claim that those extractions are already complete. Project dependency checks enforce the current direction in CI.

## Placement and editing

`TileLayout` reserves explicit cells before packing unplaced or colliding tiles. The four footprints are 1×1, 2×2, 4×2 and 4×4. Layout calculations do not mutate input models.

`GroupLayout` stores group columns and vertical anchors in half-cell steps. Groups retain independent positions and gaps; only intersecting bounds are displaced. A new X anchor stores horizontal logical cells; wide boards retain their positions and scroll rather than rewriting them on narrow screens. Preview and commit use the same calculation, preserving each tile's identity, size and internal coordinates.

A schema-4 `TileGroup.IsStandalone` entry stores exactly one independent tile. It renders without a group header/menu and occupies only that tile's width and height. Its tile column supplies the offset inside the board column; its vertical anchor belongs to the board. This is an explicit ReStart extension requested for detached tiles, not a claim about Windows 10's internal model. Ordinary groups measure occupied content; the configured 6/8 cells limit internal wrapping. Group X anchors snap in half-cell steps.

`GroupBoardPanel` uses the same rectangles for measure and arrange. `LayoutEditor.Detach` freezes visible anchors and moves ownership once. `FolderExpansion` adds temporary inline content without changing saved root rows. Its width is the maximum occupied edge of root and child placements, shared by Core collision bounds and WPF measurement; the configured wrap limit is not an empty minimum width. Expanded independent folders keep the root tile's horizontal position. Only groups that actually intersect the expanded footprint are displaced, and closing restores the saved baseline.

`LayoutHistory` retains deep snapshots of groups and one-level children only, bounded to 100 edits and 32 MiB. Successful writes record one operation; identical saves retain redo. Editing after undo drops the redo branch. Preferences, upgrade metadata, live-script runtime state and external files remain outside history. Undo/redo persists through the same atomic store and restores its cursor if writing fails. History lives only in memory and survives hiding Start, not process exit.

Edit mode suppresses tile activation and uses stable IDs for selection across redraws and history restoration. Folder parents and children cannot be selected together. `TileBatchMove.Plan` copies the layout, freezes existing anchors, validates a rigid selection and reserves selected cells before reflowing conflicts. Open-space moves create one unnamed group by default, or reserve independent entries when the drag requests free placement. Invalid and cancelled plans leave the source unchanged; preview and commit share the plan. A one-entry cache avoids recomputing the same snapped destination. The group menu explicitly compacts selected tiles; dragging preserves their relative positions.

Drop routing distinguishes group cells, expanded folder children, tile-over-tile folders, and empty board space. Empty-space drops create unnamed groups by default; `PinOnBoard` uses the same persisted `FreeTilePlacement` preference for new app/custom pins. Alt overrides an empty-space drag without persisting the preference. Shift suppresses overlap intent, so selected destination cells displace neighbors rather than creating or entering folders. Native defaults also apply over retained legacy independent entries. Single tiles and non-folder selections can create folders; nested folders are rejected. A one-child folder remains a folder until its last child is removed.

The optional free-mode overlap gesture uses `TileGrouping.Plan` to collect independent roots into an ordinary group. Its copied plan reserves earlier neighbors before placing a new header. This compatibility extension is inactive in native mode; merely holding Alt does not enable it. Loading schema 4 never converts existing entries or folder children.
Optional free-mode independent grouping starts at 40% overlap of the smaller tile area and arms after 300 ms. A tracked target stays eligible down to 30% overlap so small pointer drift does not restart the timer. Leaving that tolerance resets the dwell. Folder creation/addition uses 65% entry overlap, 55% retained overlap and a 600 ms dwell. These are ReStart interaction choices, not measured Windows shell constants.

Single-tile preview and commit share one resolver. Root overlap also resolves compact independent targets whose bounds do not contain a larger dragged tile's center. During OLE dragging, the dwell timer retains the latest drag-event position in viewport coordinates and reprojects it after scrolling. It does not poll WPF's mouse device, which can still report the original grab position while OLE owns pointer tracking. Leaving the content or ending/cancelling a drag retires the timer.

`PlacementTransitions` owns layout-neutral translation clocks, retains press transforms and retargets from current displayed offsets with a 200 ms cubic ease-out. `MainWindow.PlacementMotion` maps old/new stable IDs across commits and group layout changes. Logical origins are computed without render transforms, so animation cannot redirect a hover. Identical snapped plans are cached and do not restart clocks or rebuild views. Reduced motion settles offsets immediately; hide/rebuild cancels retained clocks. Hidden documentation capture samples the same easing curve at synthetic frame times, without a live clock or deferred pause command; leaving capture resumes ordinary animation from the displayed value.

The drag ghost and time-based edge scrolling share a session-scoped `CompositionTarget.Rendering` subscription. Native cursor coordinates are read once per frame, and a retained translation moves the ghost without Canvas layout invalidation. Alt/Shift changes refresh a stationary pointer proposal, including when edge scrolling is disabled. End/cancel/hide/exit removes the static event subscription.

## Catalog and shell

`AppCatalog` enumerates AppsFolder and user/common Start-menu .lnk/.url files on dedicated STA threads. User entries win for equal relative paths. SHGetFileInfo supplies localized display names; directory paths remain available for `AppListTree`.

`AppCatalogLayout` matches explicit AUMIDs, unique target-plus-argument identities, then unambiguous names. It preserves existing shell IDs and keeps ambiguous shortcuts distinct. Icons are obtained with IShellItemImageFactory using ICONONLY and SCALEUP, avoiding miniature folder/document thumbnail badges. Images are frozen for WPF sharing and native handles are released.

App directories expand inline. Column balancing keeps headings and initial children together. Search uses the flat catalog, including closed directories. Input preferences are applied before catalog loading; completing the catalog reruns any pending query without taking navigation focus.

Four independent STA workers load icons into frozen images. `IconCache` stores PNG pixels under SHA-256 identities in the user's local data folder, with a one-day refresh, file length/write-time invalidation and a 1,024-entry bound. Damaged or inaccessible cache entries fall back to the Shell. No source paths or app-name index are stored in the cache; deleting it is safe. Catalog/icon refreshes rebuild the board twice during initialization rather than once per icon batch.

Each icon worker explicitly initializes COM. If the 64-pixel image factory cannot return a filesystem icon, the [SHGetFileInfo full-icon API](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetfileinfow) supplies a fallback; its native icon handle is released after copying the pixels.

Search results use native ListBox selection. The first result is highlighted while the native TextBox retains its caret; arrows move row focus and selection, and Enter invokes the selected rendered action. A same-query refresh retains the selected app identity even if ranking changes.

Web and Windows/cloud actions are rows in that same selector with stable action identities rather than catalog app identities. Tab/Shift+Tab traverse rows and preserve an exit at the list boundary. Query changes reset explicit selection; late local results can replace only a passive online fallback. An unfinished local query does not preselect an external action. Selection events outside a guarded refresh, including accessibility selection, mark the user's choice as explicit. Enter dispatches the selected rendered row and never performs a separate fallback lookup.

`AppSearch` separates text-match strength from optional usage tie breaking and accepts the Windows name comparer. `AppActivity.Usage` merges enabled local/Windows observations transiently; search does not persist queries or turn on history. Windows shortcut history exclusions survive catalog merging. Recently added uses three collapsed rows and explicit expansion, with discovery dates kept distinct from installation timestamps. `WebSearchQuery` is a pure, bounded HTTPS URL builder; only an explicit UI action launches the browser. Windows/cloud handoff remains a separate Windows-owned search surface without account credentials. A cancellable coordinator transfers bounded literal text only to its focused accessibility Value provider, after checking the exact protected Search executable and control ancestry. One background MTA worker avoids UI-thread automation and bounds concurrent provider calls; returning cancels pending transfer before dismissing the verified foreground search with balanced Escape. Physical modifier release is awaited before Escape, and launcher activation waits for dismissal. No clipboard, global text input, process termination or background-window hiding is used.

Executable search metadata is detached from launch identities. The catalog STA reads shortcut targets, current-user installed package manifests and matching per-user/machine App Paths registrations; it retains only executable basenames as aliases. Package XML is bounded and rejects DTDs/external resources. Unchanged package manifests are cached in memory and invalidated by location, modification time and length; missing packages retire cached metadata. Core merges preserve user-shortcut precedence and argument-based identity matching. Argument-bearing shared-executable shortcuts receive secondary aliases so developer prompts do not displace an ordinary command prompt. The search matcher never interprets command text or ranks private directory names.

The catalog is refreshed asynchronously on reopening with a five-second coalescing interval, and after thirty seconds while visible. Concurrent refresh requests share a task. A failed enumeration retains the last successful snapshot. Refresh waits for drags, inline edits and dialogs before replacing rows, preserves the selected installed app and never deletes user pins. Start-menu folder paths are published as one completed dictionary rather than cleared during enumeration. Only icon pixels are cached on disk; the application list is an in-memory snapshot.

`AppShellCommands` reads IContextMenu canonical verbs on an STA and displays supported enabled commands. Invocation re-queries the command ID. Preview never invokes them. App launch targets are passed as shell identities or individual arguments, not evaluated as shell command text.

## Lifetime and input

A per-user/session mutex prevents duplicate normal instances across versions and paths. A named event activates the existing instance. Preview has a separate scope. Background duplicate launches do not open the menu.

The initial foreground presentation uses `StartupWindow` while catalog, icons and initial tile frames are prepared. It displays the shared app logo, progress and Cancel, without a search field. A clipped native TextBox preserves typeahead and IME composition; the query and an optional Enter intent transfer to the prepared launcher. Worker startup overlaps icon loading. Missing initial frames receive bounded retries without rerendering every healthy tile during data waits. The regular script timer yields to startup preparation. Hidden content is measured before script bounds are sent, and chosen photos/system-rate samples are allowed to settle. External data and failed scripts produce bounded loading/error states rather than blocking Start indefinitely. Esc, a second toggle, taskbar dismissal or deactivation cancels presentation without a later unsolicited popup. Sign-in background initialization shows no splash and executes no tile scripts or data reads until Start is requested. Subsequent presentations reuse loaded icons and cached frames.

Low-level hooks run a short Win32 message loop on a dedicated thread. A bare Windows key toggles ReStart; combinations replay the pending Windows-key down. UI work is dispatched. Hooks, hotkeys and workers are released on exit. Native Start-button capture uses recent UI Automation bounds scoped to Explorer's primary/secondary taskbars; no DLL injection or guessed hit regions are used.

While Start is visible and close-on-deactivation is enabled, an out-of-context `EVENT_SYSTEM_FOREGROUND` subscription observes subsequent activations even if a taskbar thumbnail already deactivated WPF. The callback rechecks the current window, ownership, visibility generation and event time before dismissing. Owned dialogs and transient taskbar/menu surfaces are excluded; taskbar thumbnail clicks also use the click-dismiss path. Observation is unregistered when hidden, disabled or disposed. Dialog and drag guards still apply.

Sign-in startup manages one current-user Run value, reconciles its actual state, and restores it if settings saving fails.

`TabletIntegration` serializes the launcher's temporary taskbar reveal on a background worker. Device/display/settings messages only queue work. Windows owns automatic hiding: the only active choice is whether to reveal an automatically hidden taskbar while ReStart is open. Old tablet enable/keyboard/hide fields remain readable for layout compatibility but create no shell effects. Touch handling and desktop Start hooks are independent of them.

Taskbar effects are limited to an automatically hidden taskbar on the launcher's monitor and its exact Explorer window/process lifetime. Fixed taskbars and new hide leases are excluded. `TaskbarLease` takes an exclusive private recovery lock, saves and rereads a bounded recovery record, then waits for an independent same-executable watchdog handshake before applying reveal geometry or stacking changes. The owned launcher sets the documented `NonRudeHWND` property before showing when reveal is enabled, preventing automatic full-screen classification from pushing the taskbar behind it. Reveal verifies front order and preserves launcher bounds. A canceled or superseded request is checked again after readiness. Preference, monitor and Explorer identity changes invalidate the old lease. Release uses a freshly read rectangle and allows Explorer's `WM_WINDOWPOSCHANGING` handler to reconcile current state; it never replays captured coordinates or visibility. Only an owned topmost promotion may be undone. Legacy hide records can be recovered, but never acquired. The independent watchdog validates its parent's executable, session and start time and recovers only that parent's abandoned record after exit. A later owner's record is untouched. The implementation never writes auto-hide configuration or injects Explorer code. Preview verification supplies inert shell/storage dependencies and uses owned native windows.

Microsoft documents the launcher property under [ITaskbarList2::MarkFullscreenWindow](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-itaskbarlist2-markfullscreenwindow). [ABM_GETSTATE](https://learn.microsoft.com/en-us/windows/win32/shell/abm-getstate) reads the Windows preference; no setter is used. [SetWindowPos](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowpos) documents the position notification suppressed only during temporary reveal and explicitly allowed again during release.

On Windows 11, a visible tray HWND does not imply visible taskbar content. Its direct composition bridge can remain hidden after the outer tray is positioned. Recovery records therefore include a bounded inventory of the exact content children and original visibility. Each operation validates the tray's Explorer process lifetime, direct parent relationship, process and content class again. Reveal shows those children without activation and checks their visibility. Release first hands positioning back to Explorer, then restores a previously hidden child only if Windows still uses auto-hide and the current registered tray is actually offscreen apart from its reveal strip. A visible, hovering or partially revealing tray, a fixed preference, a replaced child or an old record without child data cannot trigger that restoration.

Some secondary trays do not reconcile an externally installed visible rectangle during the first handoff. When Windows still uses auto-hide, the rectangle is still exactly the one installed by the lease, and neither the pointer nor foreground is interacting with the taskbar or an associated popup, recovery requests the current edge's hidden rectangle with normal position notifications enabled. It never replays captured desktop coordinates. Reveal refreshes the native frame and invalidates child content only when a reveal change was needed.

A secondary tray can also retain a one- or two-pixel native clipping region after its outer window and composition child become visible. Recovery snapshots include bounded window-local clipping geometry. Reveal removes only the exact full-length hidden strip at the current docking edge; arbitrary custom regions remain untouched. Release restores a captured strip only while the matching tray is physically hidden, Windows still uses auto-hide, and the region is still unrestricted as installed by this lease. Native region changes, visible/hovering trays and changed preferences take precedence. Region assignment uses documented [GetWindowRgn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getwindowrgn) and [SetWindowRgn](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowrgn) semantics, including native resource ownership. Older recovery records without clipping data cannot initiate region changes.

The appbar registry remains the preferred monitor/edge source. Some secondary Explorer trays are absent from that registry while Windows auto-hide is enabled. Only for a verified secondary tray, exact full-length visible or two-pixel hidden edge geometry can resolve that missing registration. Partial animation, unrelated rectangles and a disabled Windows auto-hide preference cannot use this fallback.

The native launcher and wallpaper keep their existing bounds. A separate `NativeContentArea` resolver reserves only the overlapping taskbar strip inside the WPF `ContentArea`, converting physical pixels using the current DPI. Both rail variants, the power controls, scrolling content, notices and drag hints share that safe area. The drag ghost retains full-window coordinates. Disabling or releasing the taskbar lease removes the content reservation, including while the launcher is hidden.

## Persistence, updates and credentials

Tile integration declarations are requests. The host's `TileIntegrationBroker` validates the current tile/package identity, integration, entity, action and request/connection fingerprints against a separately saved local grant. `data.sources` is the active adapter: native **Save and approve** creates a DPAPI-protected, tile-specific read grant; credentials are stored separately and never enter the worker context. Every file/HTTP operation rechecks approval after transport queueing and before result publication. Revocation clears host caches, and a changed approval revision prevents an in-flight old result from being published. Changed declarations, destinations, copied tile identities and package reloads cannot inherit unrelated approval. The broker's entity/action contract has fake-provider tests for future adapters; a Home Assistant dashboard or service adapter is not implemented.

Schema 4 stores tiles, preferences, independent entries, producer version and the last upgrade record. Schemas 1–3 migrate on load; their original bytes are preserved before the first new save. Same-schema application upgrades also receive durable backups. Normal writes use a temporary file and File.Replace with a rotating .bak. Future schemas or newer producer versions are read-only. See [migration](migration.md).

`ReleaseClient` validates bounded public GitHub release pages, semantic versions and architecture-matching ZIP/checksum pairs. The app owns a timeout-limited HTTP client with redirects disabled. Checks are single-flight, canceled at exit and disabled in preview. No update credentials are accepted or sent. See [updates](updates.md).

## Rendering and resources

`AppTileArtwork` parses the selected application manifest and ranks bounded filename-qualified raster variants without OS dependencies. `TileArtworkLoader` reads only requested pins' package manifests or adjacent desktop VisualElements manifests on a background STA. Approved roots, XML/entity limits, reparse rejection, raster decoding bounds and a shared pixel budget keep these static assets separate from script execution and network sources. The presentation coordinator rejects stale reads, keeps image selection out of search/app-list icons, and updates image surfaces without rebuilding live tile browsers. Installed artwork is enabled by default; Settings preview/discard and high-contrast fallback apply independently of the default-off notification compatibility reader. Supported live notification frames take precedence over static images.

The native window uses the pointer monitor's working area and PerMonitorV2. WPF content uses DIPs and logical cells. The wallpaper blur is an approximation of the original composition.

Warm presentation keeps the existing board, account picture and shortcut controls. Monitor wallpaper lookup, file metadata and image decoding run as one coalesced background operation; revision checks discard results superseded by preferences or another opening. Frozen pixels cross back to the dispatcher. Settings preview still applies its explicit wallpaper changes immediately.

The platform fixture checks actual connected-monitor working areas and native/WPF DPI agreement without registering production integration or reading a user catalog. Its default host remains hidden; an explicit visible mode exercises the launcher HWND. Both use the production `MonitorPlacement` helper, which lets WPF process DPI changes before coalescing a physical working-area correction. Recorded two-display runs cover 100%/125%/150% scaling and a mixed portrait/landscape configuration. UI Automation provider checks cover navigation, app tiles and selected search results separately from actual Narrator recap checks; see [observed coverage](fidelity.md#observed-platform-coverage).

Theme resources cover controls, scrollbars, dialogs and calendar. High contrast overrides effects. Modern app tiles use uniform translucent plates; Classic tiles share a global accent. Explicit per-tile color overrides are a ReStart extension and can be reset; high contrast still wins. Optional Start-surface accent applies to dark mode.

Five color families each provide light and dark palettes, selected independently of the base mode. The optional local `ColorThemeId` selects a family (null/missing marks legacy RGB, empty marks intentional custom RGB); System resolves it against the current Windows shell mode without rewriting stored RGB fallback values. Exact legacy RGB palettes are recognized when opening Settings, while ordinary loading preserves them. Editing either RGB field leaves the family and retains custom values across mode changes. Reset/default colors clear the family identity and classic Start-accent flag. An empty background retains the previous base-theme behavior; a custom background derives light/dark text, control surfaces and title-bar treatment from its luminance. Muted text, focus indicators and scrollbars retain readable contrast, and filled accent actions choose black or white ink. The same dynamic resources cover the splash, expanded navigation and settings. Color drafts are validated before saving; preset selection and arbitrary RGB fields remain local preferences, outside layout undo/redo. These color themes are ReStart extensions.

Expanded navigation uses the [documented MDL2 glyph mapping](https://learn.microsoft.com/en-us/windows/apps/design/iconography/segoe-ui-symbol-font), including AllApps (E71D), through `RailLabel`: a fixed-width Segoe MDL2 Assets icon column and a separate localized caption. Accessibility names belong to each action and do not depend on decorative Unicode symbols in translated text.

Typed `TextKey` references resolve eight embedded JSON catalogs. Custom labels and OS app names are preserved; default live-tile titles resolve in the selected language. Public/protected APIs require XML documentation; CS1591 is a build error.

## JavaScript boundary

Visible live tiles share four workers, a fresh Jint realm per render, and bounded JSON input/output over current-user-only asynchronous named pipes. The parent enforces a timeout independently of pipe cancellation and owns resource-limited Job Objects. Hiding Start retires workers; successful JSON state survives hiding but resets on reload/exit. Capability-gated host samplers and selected-folder images never expose general file/network APIs. A watched library discovers metadata without executing sources. This is process isolation, not an OS privilege sandbox. See [the API guide](javascript-tiles.md).

The optional data.sources path is owned by the UI host, outside Jint: TileDataTransport shares four bounded asynchronous read slots; TileDataSource coalesces requests, revalidates, backs off and retains the last good snapshot. ScriptDataRuntime adapts named inputs to JSON context and cancels them when hidden. ScriptDataBindings encrypts explicit connections with current-user DPAPI in data-bindings.dat. Import/export never transfers those bindings. No JS-provided runtime URL is accepted and no response triggers shell execution.

## Web tiles and authoring

Version 2 packages use `HtmlTileView`, backed by WebView2 composition controls so browser surfaces remain inside WPF selection, drag, clipping and focus visuals. Views are cached by tile ID across board redraws, reparented on the dispatcher, suspended on hide and disposed on retirement. Each has a generated HTTPS origin; a resource handler serves explicit in-memory package files/assets and an optional opaque image. It never maps the installed folder. A JSON message bridge delivers context/state and optional synthetic clicks; no CLR/OS object is exposed. Declared direct networking also needs an installed-tile grant. Imports retain only grants already present for matching local tile/package IDs.

Native version 1 packages continue through the isolated worker pool. Scheduling tracks each tile independently: an awaiting tile does not prevent another due tile from updating. A short dispatcher poll avoids missing a one-second deadline by a few milliseconds. Browser clocks/Canvas may animate locally between snapshots; the Orbit dial reads PC wall time rather than an old queued snapshot, and respects reduced motion.

Tile Studio owns source editors, offline sample context and four preview sessions. Web previews always disable direct networking and never read saved bindings or user files. Library and installed saves validate UTF-8 limits and replace a manifest last with rollback, preserving stable installed IDs and host bindings. The package owns HTML/CSS; the host owns tile footprint, selection and integration.

Global/group placement locks are preferences outside undo history. Core planning checks effective geometry and membership before committing; keyboard editing and drag/drop share the persistence gate. Separate backgrounds are decoded into managed GUID-named PNGs, without storing their original paths. Account pictures come from read-only Windows account metadata, with glyph fallback; synthetic preview mode never reads them. A session whose persisted layout is externally deleted cannot silently recreate it on exit.

## Settings presentation and update readiness

`SettingsWindow.Preview` owns a detached preferences draft, preview debounce, close decisions and per-content listener cleanup. `MainWindow.SettingsPreview` exposes those values only through `DisplayPreferences` to visual consumers. The committed `Document.Preferences` remains the source for persistence, shell integration and startup behavior. Saving clones the draft; discarding removes the overlay, so later layout saves cannot capture abandoned appearance or language changes. Language rebuilds dispose old library watchers and update subscriptions before replacing controls.

`PortableUpdates.Prepared` keeps a bounded installation-specific index of an explicitly downloaded workspace. It restores readiness only after revalidating both inventories, payload/helper hashes, version, architecture and workspace ancestry. The handoff refreshes the current PID/creation time and still requires explicit restart consent. A persistent nonmodal reminder represents readiness; ordinary process startup does not apply a staged update.

## Profile archives and tile resilience

`ProfileBackup` is a UI-independent, allowlisted archive service. `ProfileRestore` owns newly staged resource IDs until an atomic writer commits its detached layout. Settings resolves drafts, confirms restore and preserves local shell integration before writing; the window adopts the persisted profile afterward. Original resource files are never replaced.

`LiveTileSessions` is the dispatcher-bound disposable owner for script/data lifetime. `LiveTileRecovery` uses monotonic retry deadlines and a per-tile failure budget. `HtmlTileView` classifies fatal renderer/browser events; the launcher replaces failed presentations without discarding host JSON state or queued input. Browser environment caches are invalidated for browser-process exit. Automatic recovery can be disabled; repeated failures pause only the affected tile until Reload.

Production scheduling intersects tile bounds with the scrolled viewport plus a 24-DIP warmup margin. Offscreen browser presentations and data reads pause; on return they resume from retained host state. The pause switch is independent of recovery. Headless documentation bypasses viewport filtering unless the dedicated scheduling fixture opts in.

Opening schedules a viewport refresh after layout rather than waiting for the periodic clock. Visible browsers resume before offscreen suspension completes. Hidden launchers stop metrics/data work but retain idle native workers waiting for pipe input; shutdown, explicit resets and invalidation still dispose them. Package source reads and validation run outside the dispatcher, with the same file bounds and stale-generation rejection before presentation. CPU/network tiles retain their last good frames for at most 1.5 seconds while rate sampling restarts.

Visible composition tiles retain one in-memory screenshot, refreshed at most once per five seconds without awaiting it in the input/render path. Hidden tiles do not capture or execute periodic updates. Reopening briefly shows that last-good image until a fresh render replies; it is neither a persisted cache nor a guarantee of current external data. Headless folder miniatures keep their existing captured presentation path.
