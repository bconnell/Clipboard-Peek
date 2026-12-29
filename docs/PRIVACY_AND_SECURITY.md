# Privacy and security

Clipboard Peek reads plain text from the operating system clipboard and displays one current preview locally. It starts hidden and records only a fixed-size in-memory fingerprint of the complete starting clipboard text or a native clipboard sequence token. The initial text is not previewed. On Windows it also reads a native clipboard sequence token. No clipboard data is sent or stored remotely. There are no clipboard history files, analytics, network APIs, marketing email, remote fonts, session replay, telemetry, remote monitoring, subscription features or uploaded content.

| Data | Lifetime |
| --- | --- |
| Clipboard preview | Process memory until replaced, cleared, or closed |
| Change marker | SHA256 digest in process memory until replaced or closed |
| Actual system clipboard | Owned by the operating system; monitoring never writes to it. Explicit user Copy can replace clipboard text. |

Hide masks the preview visually but retains content in memory. Freeze stops reading while active. Clear clears the local preview, not the system clipboard. Standard Copy in the read-only text control is a user-initiated write. A delayed read from before Clear or Dismiss is not allowed to reopen the preview. Undo history is disabled. This is not secure encryption or a secret management tool. Screen recording, remote desktop or forwarded displays, shoulder surfing, crash dumps and local privileged access can expose copied secrets.

Input is rendered as text and not executed. The latest text is preserved in memory without an application-imposed character limit; exceptionally large content can consume significant memory. Clipboard exceptions are handled without writing contents to logs. Windows and Linux desktop behavior depends on the compositor/window manager and security context. No administrator privileges are expected.

The MIT license covers the original project code. Third party notices and actual redistributable package rights need verification. COPPA and age data, cookies and tracking, consent, marketing email, recurring billing, uploads and copyright complaint handling are not active product features; reevaluate if the product adds them. Accessible use, honest claims, local privacy and compliant distribution remain release gates.
