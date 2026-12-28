using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using ClipboardPeek.Validation;
using ClipboardPeek.Core;

static void Require(bool condition, string description)
{
    if (!condition)
    {
        throw new InvalidOperationException($"Failed: {description}");
    }
}

if (args.Length != 0)
{
    try
    {
        if (args.Length == 2 && args[0] == "--verify-nuget-audit")
        {
            ReleaseAudit.Verify(File.ReadAllText(args[1]));
            Console.WriteLine("Verified complete NuGet transitive vulnerability report: no findings.");
        }
        else if ((args.Length == 3 || args.Length == 4) && args[0] == "--verify-bundle")
        {
            string? expectedRuntime = args.Length == 4 ? ReleaseDependencies.ReadRuntimeVersion(args[3]) : null;
            Console.WriteLine(ReleaseBundle.Verify(args[2], args[1], expectedRuntime));
        }
        else if (args.Length == 5 && args[0] == "--verify-dependencies")
        {
            Console.WriteLine(ReleaseDependencies.Verify(args[1], args[2], args[3], args[4]));
        }
        else
        {
            Console.Error.WriteLine("Expected --verify-nuget-audit <json-file>, --verify-bundle <rid> <executable> [inventory], or --verify-dependencies <rid> <assets> <inventory> <sdk-version>.");
            Environment.ExitCode = 2;
        }
    }
    catch (Exception exception) when (exception is IOException or JsonException or InvalidOperationException or
        FormatException or ArgumentException or KeyNotFoundException)
    {
        Console.Error.WriteLine("RELEASE BLOCKED: " + (exception is InvalidOperationException ? exception.Message : exception.GetType().Name));
        Environment.ExitCode = 1;
    }
    return;
}

PreviewState preview = new();
Require(preview.CapturedText is null, "preview starts empty");
Require(!preview.Observe(null), "null clipboard is ignored");
Require(!preview.Observe(string.Empty), "empty clipboard is ignored");
Require(preview.Observe("123 Main Street"), "new text is captured");
Require(!preview.Observe("123 Main Street"), "same text does not refresh");

preview.SetFrozen(true);
Require(!preview.Observe("secret"), "frozen preview ignores changes");
Require(preview.DisplayText == "123 Main Street", "frozen text remains visible");
preview.SetFrozen(false);
Require(preview.Observe("revised"), "resume accepts changed text");

preview.SetMasked(true);
Require(!preview.DisplayText.Contains("revised", StringComparison.Ordinal), "mask conceals text");
Require(preview.Observe("new masked text"), "mask still allows monitoring");
Require(!preview.DisplayText.Contains("new masked text", StringComparison.Ordinal), "mask conceals newly copied text");
preview.SetMasked(false);
Require(preview.DisplayText == "new masked text", "unmask restores latest text");

preview.Clear();
Require(preview.CapturedText is null, "clear removes preview");
Require(!preview.Observe("new masked text"), "clear does not redisplay same clipboard text");
Require(preview.Observe("new copy"), "new clipboard content appears after clear");
Require(preview.Observe("multi\nline\ttext 😀"), "multiline Unicode text accepted");
Require(preview.DisplayText.Contains("😀", StringComparison.Ordinal), "Unicode preserved");

string largeText = new('x', 1_048_576);
Require(preview.Observe(largeText), "large text is captured");
Require(preview.CapturedText == largeText, "complete text preserved");
Require(preview.DisplayText == largeText, "complete text displayed");
Require(!preview.Observe(largeText), "identical large text ignored");

string changedTail = largeText[..^1] + "y";
Require(preview.Observe(changedTail), "same-length tail change detected");
Require(preview.CapturedText == changedTail, "changed tail preserved");

preview.SetMasked(true);
Require(preview.DisplayText != changedTail, "large text remains maskable");
preview.SetMasked(false);
Require(preview.DisplayText == changedTail, "unmask restores complete text");

preview.SetFrozen(true);
Require(!preview.Observe(largeText), "freeze preserves large preview");
preview.SetFrozen(false);

preview.Clear();
Require(preview.CapturedText is null, "clear releases large preview");
Require(!preview.Observe(changedTail), "clear suppresses unchanged large text");
Require(preview.Observe(largeText), "changed large text appears after clear");
ClipboardChangeGate largeGate = new();
Require(!largeGate.Observe(largeText, null), "complete large clipboard baseline remains hidden");
Require(!largeGate.Observe(largeText, null), "identical large clipboard remains quiet");
Require(largeGate.Observe(changedTail, null), "same-length tail change beyond former limit is detected");
Require(!largeGate.Observe(changedTail, null), "identical changed large content stays quiet");
largeGate.Reset();

ClipboardChangeGate largeNativeGate = new();
largeNativeGate.PrimeSequence(600);
Require(largeNativeGate.HasUnchangedNativeSequence(600), "unchanged native token avoids repeated large reads");
Require(largeNativeGate.Observe(largeText, 601), "new native sequence admits complete large text");
Require(largeNativeGate.Observe(largeText, 602), "identical large native recopy remains detectable");
largeNativeGate.Reset();

preview.DisposeContent();
Require(preview.CapturedText is null, "close clears preview reference");
Require(preview.Observe("new session"), "core model can be reused after disposal");

ClipboardChangeGate gate = new();
Require(!gate.Observe("existing before launch", 101), "startup text does not show");
Require(gate.IsPrimed, "startup clipboard was primed");
Require(!gate.Observe("existing before launch", 101), "idle clipboard does not show");
Require(gate.Observe("new copy", 102), "new clipboard content shows");
Require(!gate.Observe("new copy", 102), "unchanged clipboard stays quiet");
Require(gate.Observe("new copy", 103), "copying identical text again shows on Windows");
Require(!gate.Observe(null, 104), "nontext clipboard does not show");
Require(gate.Observe("new copy", 105), "new text after a nontext item shows");
Require(!gate.Observe("new copy", null), "missing sequence uses text comparison");
Require(gate.Observe("different", null), "cross-platform text changes show");
gate.Reset();
Require(!gate.IsPrimed, "reset discards baseline");
Require(!gate.Observe("different", null), "post-reset first observation stays hidden");

ClipboardChangeGate earlyStartup = new();
earlyStartup.PrimeSequence(500);
Require(earlyStartup.HasUnchangedNativeSequence(500), "unchanged Windows clipboard needs no repeated read");
Require(!earlyStartup.HasUnchangedNativeSequence(501), "new Windows clipboard must be read");
Require(!earlyStartup.Observe("existing content", 500), "startup content stays hidden if sampled asynchronously");
Require(earlyStartup.Observe("copied immediately after launch", 501), "copy after immediate native baseline opens viewer");
earlyStartup.Reset();
Require(!earlyStartup.IsPrimed, "immediate startup baseline resets");

PreviewState repeatedCopy = new();
Require(repeatedCopy.Observe("same text"), "first preview copy captured");
repeatedCopy.Clear();
Require(!repeatedCopy.Observe("same text"), "clear suppresses idle redisplay");
Require(repeatedCopy.Observe("same text", force: true), "explicit second copy restores cleared text");
Require(repeatedCopy.DisplayText == "same text", "repeated copy is readable");
repeatedCopy.DisposeContent();

// A user action that occurs while a clipboard retrieval is awaiting must
// prevent that old retrieval from reopening or replacing the preview.
ClipboardChangeGate interruptedRead = new();
interruptedRead.PrimeSequence(700);
ulong pendingBeforeClear = interruptedRead.ReadRevision;
interruptedRead.PrimeSequence(701);
Require(!interruptedRead.ObserveIfCurrent("old pending copy", 701, pendingBeforeClear),
    "clear rejects a read begun before the clear action");
Require(interruptedRead.HasUnchangedNativeSequence(701), "clear does not unprime current token");
ulong freshAfterClear = interruptedRead.ReadRevision;
Require(interruptedRead.ObserveIfCurrent("fresh copy after clear", 702, freshAfterClear),
    "new post-clear copy still opens");

ulong pendingBeforeFreeze = interruptedRead.ReadRevision;
interruptedRead.InvalidatePendingRead(); // Freeze.
interruptedRead.InvalidatePendingRead(); // Resume.
Require(!interruptedRead.ObserveIfCurrent("stale copy during freeze", 703, pendingBeforeFreeze),
    "freeze/resume rejects stale asynchronous clipboard result");
Require(interruptedRead.ObserveIfCurrent("copy read after resume", 703, interruptedRead.ReadRevision),
    "stale result did not consume the next real clipboard change");

ClipboardChangeGate fallbackRead = new();
Require(!fallbackRead.Observe("baseline", null), "fallback startup stays hidden");
ulong pendingBeforeDismiss = fallbackRead.ReadRevision;
fallbackRead.InvalidatePendingRead();
Require(!fallbackRead.ObserveIfCurrent("old pending result", null, pendingBeforeDismiss),
    "fallback dismiss rejects stale asynchronous read");
Require(fallbackRead.ObserveIfCurrent("fresh result", null, fallbackRead.ReadRevision),
    "fallback is not wedged by invalidation");
ulong pendingBeforeExit = fallbackRead.ReadRevision;
fallbackRead.Reset();
Require(!fallbackRead.ObserveIfCurrent("late result after close", null, pendingBeforeExit),
    "closing rejects late reads");
Require(!fallbackRead.IsPrimed, "late result cannot resurrect discarded digest");

const string cleanAudit = """
    {"version":1,"parameters":"--vulnerable --include-transitive","sources":["https://api.nuget.org/v3/index.json"],
     "projects":[{"path":"src/ClipboardPeek/ClipboardPeek.csproj"}]}
    """;
ReleaseAudit.Verify(cleanAudit);
static bool AuditRejects(string value)
{
    try { ReleaseAudit.Verify(value); return false; }
    catch (Exception exception) when (exception is JsonException or InvalidOperationException or FormatException)
    { return true; }
}
Require(AuditRejects("{}"), "empty audit rejected");
Require(AuditRejects("not JSON"), "malformed audit rejected");
Require(AuditRejects(cleanAudit.Replace("--include-transitive", "")), "direct-only audit rejected");
Require(AuditRejects(cleanAudit.Replace("ClipboardPeek.csproj", "Other.csproj")), "wrong project audit rejected");
Require(AuditRejects(cleanAudit.Replace("https://", "http://")), "insecure advisory source rejected");
Require(AuditRejects(cleanAudit.Replace("\"projects\"", "\"problems\":[{\"text\":\"feed unavailable\"}],\"projects\"")), "unavailable advisory feed rejected");
Require(AuditRejects(cleanAudit.Replace("\"path\":", "\"frameworks\":[{\"packages\":[{\"vulnerabilities\":[{\"severity\":\"High\"}]}]}],\"path\":")), "nested vulnerability rejected");
Require(AuditRejects(cleanAudit.Replace("\"version\":1", "\"version\":2")), "unrecognized report schema rejected");

Console.WriteLine("All ClipboardPeek core tests passed.");
