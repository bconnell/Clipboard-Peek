# Gold Standard release gates

Never claim that source inspection, static analysis, compilation, automated tests, native startup, screenshots, human visual quality and actual public downloads are interchangeable. Proof applies only to the exact source commit and published archive.

| Dimension | Release acceptance |
| --- | --- |
| Preservation | Audit repo and commit, no history rewrites, exact scope |
| Function | No initial popup, new post-launch copy opens, repeated Windows copy, freeze, hide, clear, tray exit/show, unpin, move, eight-way resize, tint and close |
| Boundaries | Unicode, long text, rapid changes, empty clipboard, unavailable clipboard |
| Privacy | No clipboard logs, disk history, remote transport, tracking or hidden persistence |
| Stability | No unbounded process growth, blocked clipboard handling, normal exit and restart |
| Visual | 10%, 30% and 100% tint; readable text; DPI, monitors, compositors, mouse interactions |
| Accessibility | Keyboard use, discoverability, readable default contrast and controls |
| Performance | CPU/RAM measurements on a modest desktop; high text volume and idle poll |
| Windows | Compile and packaged PE validation plus actual Windows 10/11 manual GUI acceptance |
| Linux | Compile and virtual X display smoke plus manual X11 and supported Wayland inspection |
| Supply chain | Audit known dependency vulnerabilities, review IP notices, generate SHA256 digests |
| Public truth | Package names, README links and limitations match actual released behavior |
| Release | Human acceptance and exact candidate validation before authorized version tag |

The GitHub workflow performs build and core test execution on Windows and Linux, package audit, self contained publishing, Linux virtual display startup smoke and package digest checks. It does not claim the unrun manual visual, security, performance, Windows GUI or real user tests have passed.

With hosted Actions unavailable, use `scripts/release-local-windows.ps1` on a real Windows x64 system and `scripts/release-local-linux.sh` on a real Linux x64 system. The scripts do not install frameworks or alter Git history. They build an isolated committed snapshot, preserve dirty source and use existing NuGet caches. They report actual measured resource conditions, stop owned bounded processes on failures, verify output archives, and clean only owned temporary files after evidence publication. Capture source commit, SHA256 digests and runtime proof for each exact candidate. Release archives must be manually uploaded to GitHub Releases after acceptance; they are not published from this workspace. The hosted workflow is manual-only while Actions is unavailable. The manual candidate workflow can produce archives after both build runners succeed but never publishes. Do not create the stable version tag before independent manual acceptance and owner release authorization. The repository is public; do not publish executable releases until the applicable acceptance and redistribution gates pass.

## Enforced candidate checks

- Core regression suite, including complete large-text tail changes and asynchronous read invalidation.
- The --verify-dependencies validator reads the reviewed portable inventory, matches the resolved graph, verifies signed package archive and extracted member identities, exact reviewed runtime and license files before release compilation.
- The --verify-nuget-audit validator checks the current transitive report and rejects findings, missing evidence, invalid report shape, incorrect project or unavailable audit sources.
- The --verify-bundle validator checks Windows PE/GUI or Linux ELF architecture, the complete single-file manifest, required native and managed entries, ranges, and exact expected embedded runtime.
- Packaging includes only the runnable executable, checked license inventory and notices, checksum and truthful build receipt. Archive members are verified after packaging. A tag by itself does not authorize publishing; the manual candidate workflow never creates a release.

## Applicability matrix

| Area | Applicability and evidence gate |
| --- | --- |
| Clipboard privacy and local data | Applicable: no automatic clipboard writes, local current preview, no history or telemetry, explicit Copy, safe Clear/Freeze/Dismiss and close. Source/model regression is distinct from runtime network, I/O and desktop proof. |
| Accessibility and usability | Applicable: native labels, keyboard focus and controls, tint/contrast, DPI and multi-monitor interaction, real screen-reader and manual checks. |
| Supply chain and IP | Applicable: reviewed package archive, contents, runtime, license notices, original project assets and exact release archive; independently confirm redistribution obligations before public release. |
| Consumer representations | Applicable: exact platform, actual availability, user-initiated clipboard actions, unsigned binary and demonstrated limitations. |
| Accounts, billing, subscription, payment, ads, trackers, cloud storage, marketing email | Not applicable to the current local-only design; reevaluate with any feature addition. |
| Children's data | No age collection, accounts or upload in the current design; COPPA/other collection-specific obligations are not triggered by documented behavior alone. Reassess if data collection changes. No legal certification claimed. |
| Failure and resources | Applicable: stale reads, large texts, idle poll, locked clipboard, crash/restart, bounded builds and owned artifact lifecycle. Confirm representative low-resource native behavior. |
| Data rights and retention | No remote user-data repository in current architecture. Local retention, explicit copy, OS clipboard, extraction cache, screen capture and process-memory caveats remain applicable. |
