using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Qareen.Core;

namespace Qareen.Revit;

/// <summary>Listens on a pipe of this computer that only the same Windows user can open. One question, one answer, then it hangs up.</summary>
internal sealed class BridgeServer : IDisposable
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(45);
    private readonly Func<BridgeAsk, string, Task<string>> _answer;
    private readonly CancellationTokenSource _stop = new();

    public BridgeServer(Func<BridgeAsk, string, Task<string>> answer) { _answer = answer; _ = Task.Run(Listen); }
    public void Dispose() => _stop.Cancel();

    private async Task Listen()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = Open();
                await pipe.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                // A caller that connects and says nothing must not hold the line.
                using var _ = _stop.Token.Register(pipe.Dispose);
                using var reader = new StreamReader(pipe, new UTF8Encoding(false), false, 4096, true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true) { AutoFlush = true };
                var line = ReadLine(reader);
                if (await Task.WhenAny(line, Task.Delay(5000, _stop.Token)).ConfigureAwait(false) != line) continue;
                // One that asks and never reads the answer must not hold it either.
                await Task.WhenAny(writer.WriteLineAsync(await Answer(await line.ConfigureAwait(false)).ConfigureAwait(false)), Task.Delay(10000, _stop.Token)).ConfigureAwait(false);
                await Task.WhenAny(Task.Run(() => { try { pipe.WaitForPipeDrain(); } catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException) { /* The caller left. */ } }), Task.Delay(5000)).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception error) when (error is IOException or ObjectDisposedException or UnauthorizedAccessException)
            {
                if (_stop.IsCancellationRequested) return;
                await Task.Delay(300).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Stops at the longest legal question instead of filling Revit's memory.</summary>
    private static async Task<string?> ReadLine(StreamReader reader)
    {
        var text = new StringBuilder();
        var one = new char[4096];
        while (text.Length <= Bridge.Longest)
        {
            var count = await reader.ReadAsync(one, 0, one.Length).ConfigureAwait(false);
            if (count == 0) break;
            var end = Array.IndexOf(one, '\n', 0, count);
            text.Append(one, 0, end < 0 ? count : end);
            if (end >= 0) return text.ToString().TrimEnd('\r');
        }
        return null;
    }

    private async Task<string> Answer(string? line)
    {
        if (Bridge.Read(line) is not { } question) return Problem("unknown request");
        try
        {
            var answer = _answer(question.Ask, question.Text);
            return await Task.WhenAny(answer, Task.Delay(Patience)).ConfigureAwait(false) == answer ? await answer.ConfigureAwait(false) : Problem("Revit is busy with an open command or window. Ask the user to finish it, then try again.");
        }
        catch (Exception error) { return Problem(error.Message); }
    }

    public static string Problem(string text) => Json.Write(new System.Collections.Generic.Dictionary<string, object?> { ["error"] = text });

    private static NamedPipeServerStream Open()
    {
        var rules = new PipeSecurity();
        rules.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        rules.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        var name = Bridge.PipePrefix + Process.GetCurrentProcess().Id;
#if NETFRAMEWORK
        return new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rules);
#else
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, rules);
#endif
    }
}
