# Architecture

The C# core library owns exactly one in memory preview, its local SHA256 change marker, freeze, mask and clear semantics. It has no network, file, application discovery, account or history dependency.

The Avalonia window owns the topmost overlay, background tint, text rendering, buttons, eight transparent edge/corner resize hit zones, title drag region, and a 700 ms clipboard poll. It starts visually hidden, primes its clipboard change baseline, then shows only on a subsequent text copy. The tray menu provides manual Show and Exit while hidden. Windows monitors a native clipboard sequence token to distinguish repeated copies of identical text; other desktop platforms fall back to bounded text fingerprint comparison. Only the background surface is semi transparent. The foreground text retains full opacity.

The operating system clipboard is authoritative. Clipboard Peek is a read only process local projection. Clear intentionally suppresses redisplay of the last observed clipboard string, but does not change system clipboard contents. Freezing intentionally retains the older preview. The complete retrieved text is retained and hashed without an application-imposed character limit. The change gate also hashes complete text when a native sequence token cannot avoid the read; practical capacity depends on available memory and framework capabilities.

Closing drops application references to copied content. Managed string memory cannot be guaranteed securely erased.

Native click through, system tray, global hotkeys, autostart, persistence, cloud sync and mobile support are outside the initial release scope and require separate safety, platform and accessibility review.
