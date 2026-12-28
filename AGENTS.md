# Clipboard Peek repository guidance

- Preserve the user's existing checkout, branches, stashes, files and clipboard contents. Inspect the exact revision before editing; only build isolated committed snapshots for release.
- The clipboard is authoritative. Maintain a single current local preview; no monitoring-triggered writes, telemetry, history, undisclosed network traffic, or credential access. User-initiated standard text Copy is explicit; Clear never clears the operating system clipboard.
- No artificial clipboard-length restriction. Preserve complete text, use native sequence identity when available, and keep one retrieval in flight. Validate boundary, repeated, delayed and interrupted cases using synthetic content.
- Extend the existing C# core and Avalonia interface instead of duplicating state or frameworks. Keep the overlay accessible, readable, and simple. Never claim visual or physical acceptance from core tests or source inspection alone.
- Red/green regression evidence, dependency/notice integrity, real application packaging and independent tests apply to the exact candidate. Run only necessary tests and preserve actual failure evidence.
- Use the manual-only candidate workflow and approved included CI. No automatic release, deployment, tagging, force push, or branch pruning. Native desktop, accessibility, performance, privacy behavior, redistribution and owner release authority are required; see docs/RELEASE_GATES.md.
- Do not commit personal clipboard data, private screenshots, secrets, generated outputs, package archives, or private governance documents. Keep public claims and release links accurate.
