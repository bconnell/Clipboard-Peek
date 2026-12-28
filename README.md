# Clipboard Peek

A small, see through clipboard viewer for desktop computers. Copy plain text, switch to another app and read it without pasting. The floating overlay has a **30% default background tint**, adjustable from **10% to 100%**, and keeps its text opaque.

## Download Clipboard Peek

| Platform | Download | Run |
| --- | --- | --- |
| **Windows 10/11, 64 bit** | **Not yet available** | Planned: extract `ClipboardPeek-win-x64.zip`, then run `ClipboardPeek.exe`. |
| **Linux desktop, 64 bit** | **Not yet available** | Planned: extract `ClipboardPeek-linux-x64.tar.gz`, then run `./ClipboardPeek`. |

**No downloadable executables have been published.** The first release is blocked pending successful native compilation, dependency review, packaged runtime testing, and manual GUI acceptance. The source implementation is on `main`, with additional changes reviewed through pull requests. The release remains blocked until the exact candidate has passed native Windows and Linux acceptance. The planned archives are self contained and should not require users to install the .NET runtime. Once both files have actually been uploaded to a versioned GitHub Release and their checksums verified, this table must be updated to point directly to those specific assets.

Unsigned Windows executables may receive a SmartScreen warning. Do not bypass an unfamiliar warning without checking the source and publisher. Linux needs compatible desktop graphics libraries and a compositor.

## Screenshot

![Real Clipboard Peek floating Windows overlay showing a copied C# code excerpt, with the Unpin, Resume, Hide and Dismiss controls visible.](docs/screenshots/clipboard-peek-windows.png)

*Actual in-app screenshot from an earlier Windows prototype, supplied by the project owner. Not a mockup. The latest source also includes hidden startup, tray controls, and eight-way resizing; those changes still require native runtime acceptance.*

## How it works

1. Launch Clipboard Peek. It starts **hidden** with a tray icon, leaving the clipboard and your screen unchanged.
2. Copy plain text after launching. Clipboard Peek then appears with your new text. Preexisting clipboard content does not trigger an opening.
3. Drag its title to move it, or resize from **any of its four sides and four corners**. Use the Tint slider to see more of the application underneath. With the title region focused, arrows move the window and Shift + arrows resize it on desktops that permit programmatic positioning.
4. **Freeze** holds the current preview while other text is copied. **Hide** masks its text. **Clear** discards the preview and hides the window. **Unpin** disables always on top. **×** dismisses the window but keeps clipboard monitoring active.
5. Use the tray icon to **Show Clipboard Peek** manually or **Exit Clipboard Peek** to stop monitoring and close the app.

Clipboard Peek never automatically writes to the system clipboard or uploads copied content. You can intentionally select and copy text from the read-only preview using the standard Copy action. The application does not keep a clipboard history. There are no user accounts, telemetry, advertisements or cloud features.

### Know the limitations

- A transparent overlay is **not click through**. Mouse clicks still interact with the viewer. Native click through is not part of this release.
- **Hide** masks the displayed text but still allows clipboard updates and keeps the latest text in application memory. Use **Freeze** or close the program before copying secrets.
- **Clear** clears the preview only, not the system clipboard. It dismisses the current observed copy. On Windows, a fresh copy (even identical text) can reopen the preview; other desktops use text comparison.
- The viewer preserves the complete copied text without an application-imposed character limit. Practical capacity and rendering responsiveness depend on available memory and the desktop framework.
- The viewer polls roughly every 700 milliseconds. Windows uses clipboard sequence numbers to notice a new copy even when the text is identical. On Linux and macOS, the fallback compares text content and cannot reliably detect identical copies.
- The tray icon works on Windows and on Linux desktops with a compatible status indicator or AppIndicator. Some Linux desktop environments require an extension. If the tray is unavailable, a new text copy can still open the window; exit the program using your desktop's process management tools.
- Transparency, clipboard permission and rendering can vary across Linux desktops and Wayland environments. Human acceptance on the exact supported desktop is required.
- The current packages target Windows x64 and Linux x64, not macOS or phones.

## Build from source

Requires **.NET 10 SDK** and NuGet access. Portable release gates pin the reviewed SDK 10.0.405 and included runtime 10.0.16; an update requires refreshing the dependency/license inventory and rerunning affected gates. UI uses **Avalonia 12.1.4**.

```bash
dotnet run --project src/ClipboardPeek/ClipboardPeek.csproj
dotnet run --project tests/ClipboardPeek.Core.Tests/ClipboardPeek.Core.Tests.csproj
```

For a standalone Linux 64 bit publish:

```bash
dotnet publish src/ClipboardPeek/ClipboardPeek.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

Use `win-x64` to target Windows. Cross compilation is not native runtime verification.

**Local release gates:** On Windows, run the PowerShell script scripts/release-local-windows.ps1 from the repository. On Linux, run bash scripts/release-local-linux.sh. The wrappers build an isolated snapshot of the selected committed HEAD, so local edits and untracked files are preserved but not silently included. The outputs are a fixed-name checksummed candidate archive and a separate validation evidence archive in Downloads. Both verify the restored package identities, extracted package members, current transitive advisories, bundled runtime and executable structure, and included notices. Linux additionally attempts a bounded, isolated Xvfb startup check. A verified structural package is not real desktop acceptance. The local scripts do not install frameworks, change Git history, or publish a release.

The manual-only [candidate workflow](.github/workflows/build-and-release.yml) runs the same core and independent package validators on both target platforms and stages the verified executable with its exact dependency notices. No tag or successful build can publish a stable release automatically. Native Windows and Linux desktop acceptance, accessibility, performance, distribution review, and explicit release authority are separate mandatory decisions. See the [release gates](docs/RELEASE_GATES.md) and [manual acceptance checklist](docs/MANUAL_ACCEPTANCE.md).

## Documentation

[Architecture](docs/ARCHITECTURE.md) · [Privacy and security](docs/PRIVACY_AND_SECURITY.md) · [Release gates](docs/RELEASE_GATES.md) · [Native acceptance checklist](docs/MANUAL_ACCEPTANCE.md) · [Third party notices](THIRD_PARTY_NOTICES.md)

## Contributing and security

Source improvements and well documented bug reports are welcome. See [Contributing](CONTRIBUTING.md) for the local validation expectations and [Security policy](SECURITY.md) for private disclosure guidance. **Never paste real clipboard contents or credentials into issues or screenshots.**

## License

[MIT License](LICENSE). Copyright 2026 Brandon Connell.
