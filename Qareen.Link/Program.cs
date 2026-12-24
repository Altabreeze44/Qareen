using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using Qareen.Core;

namespace Qareen.Link;

/// <summary>
/// Lets an assistant on this computer talk to Qareen inside Revit: as plain commands, or as an MCP server for programs that prefer it.
/// It holds no rules of its own and cannot change the model; Qareen asks the user.
/// </summary>
internal static class Program
{
    private sealed class Tool
    {
        public Tool(string name, BridgeAsk ask, string about, string? input = null, string? inputAbout = null) { Name = name; Ask = ask; About = about; Input = input; InputAbout = inputAbout; }
        public string Name { get; }
        public BridgeAsk Ask { get; }
        public string About { get; }
        public string? Input { get; }
        public string? InputAbout { get; }
    }

    private static readonly Tool[] Tools =
    [
        new("project", BridgeAsk.Project, "Sheets, levels, delivery packages, element library and mismatches of the open Revit file. Client, project and office names are withheld."),
        new("settings", BridgeAsk.Settings, "Checklist of every setting of the open file with its current value, a verdict (good, look, weak, missing) and advice."),
        new("spares", BridgeAsk.Spares, "What nothing in the file uses, each with an id, a keep-or-delete suggestion and the reason."),
        new("understand", BridgeAsk.Understand, "Shows how Qareen reads one Arabic sentence, without doing anything.", "sentence", "One Arabic command, for example: ارفع الدور الأول 20 سم"),
        new("do", BridgeAsk.Do, "Puts one or more Arabic commands before the user in Revit. Nothing changes until the user agrees there.", "sentences", "Arabic commands, one per line"),
        new("sort", BridgeAsk.Sort, "Puts a deletion list before the user in Revit. Nothing is deleted until the user agrees there.", "ids", "ids from qareen_spares, one per line"),
        new("status", BridgeAsk.Status, "Whether a request still waits for the user, and the last message in the panel."),
    ];

    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly JavaScriptSerializer Parser = new() { MaxJsonLength = 4_000_000 };

    private static int Main(string[] args)
    {
        Console.InputEncoding = Utf8;
        Console.OutputEncoding = Utf8;
        if (args.Length == 1 && args[0] == "mcp") { Serve(); return 0; }
        if (args.Length == 0 || Tools.FirstOrDefault(t => t.Name == args[0]) is not { } tool)
        {
            Console.WriteLine("QareenLink <command>\n" + string.Join("\n", Tools.Select(t => $"  {t.Name}{(t.Input is null ? "" : $" \"<{t.Input}>\"")}  {t.About}")) + "\n  mcp  Runs as an MCP server over standard input and output.");
            return args.Length == 0 ? 0 : 2;
        }
        // Several arguments are several lines; "-" reads them from standard input, which keeps Arabic intact in every shell.
        var text = args.Length == 2 && args[1] == "-" ? Console.In.ReadToEnd() : string.Join("\n", args.Skip(1));
        if (tool.Input != null && text.Trim().Length == 0) { Console.WriteLine(Problem($"{tool.Name} needs: {tool.InputAbout}")); return 2; }
        var (answer, failed) = Send(tool.Ask, text);
        Console.WriteLine(answer);
        return failed ? 1 : 0;
    }

    private static string Problem(string text) => Json.Write(new Dictionary<string, object?> { ["error"] = text });

    private static (string Answer, bool Failed) Send(BridgeAsk ask, string text)
    {
        // Asked by pattern: other programs' pipes may have names that are not legal paths.
        var open = Directory.GetFiles(@"\\.\pipe\", Bridge.PipePrefix + "*").Select(Path.GetFileName).ToList();
        // With two Revits open, QAREEN_REVIT holds the process number of the one that is meant.
        if (Environment.GetEnvironmentVariable("QAREEN_REVIT") is { Length: > 0 } chosen) open = open.Where(o => o == Bridge.PipePrefix + chosen).ToList();
        if (open.Count == 0) return (Problem("Qareen is not listening. Ask the user to open Revit, then in the Qareen panel: روح التمبلت > المساعد الذكي > اسمح بالاتصال المباشر"), true);
        if (open.Count > 1) return (Problem("More than one Revit is listening. Ask the user to allow the connection in one of them only."), true);
        try
        {
            using var pipe = new NamedPipeClientStream(".", open[0], PipeDirection.InOut);
            pipe.Connect(5000);
            // Another account on this computer could open a pipe with our name.
            var me = System.Security.Principal.WindowsIdentity.GetCurrent().User;
            var owner = pipe.GetAccessControl().GetOwner(typeof(System.Security.Principal.SecurityIdentifier));
            if (!owner.Equals(me) && !((System.Security.Principal.SecurityIdentifier)owner).IsWellKnown(System.Security.Principal.WellKnownSidType.BuiltinAdministratorsSid)) return (Problem("The listener belongs to another Windows account, so nothing was sent."), true);
            using var writer = new StreamWriter(pipe, Utf8, 4096, true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, Utf8, false, 4096, true);
            writer.WriteLine(Bridge.Write(ask, text));
            var answer = reader.ReadLine();
            return answer is null ? (Problem("Qareen closed the connection without an answer. Try once more."), true) : (answer, answer.StartsWith("{\"error\":", StringComparison.Ordinal));
        }
        catch (Exception error) when (error is IOException or TimeoutException or UnauthorizedAccessException) { return (Problem("Could not reach Qareen: " + error.Message), true); }
    }

    /// <summary>MCP over standard input and output: one JSON-RPC message per line.</summary>
    private static void Serve()
    {
        while (Console.ReadLine() is { } line)
        {
            if (line.Trim().Length == 0) continue;
            object? id = null;
            try
            {
                if (Parser.DeserializeObject(line) is not Dictionary<string, object> message) { Reply(null, null, (-32600, "One request per line is expected.")); continue; }
                // A message without an id is a notice and gets no answer.
                if (!message.TryGetValue("id", out id)) continue;
                var method = message.TryGetValue("method", out var m) ? m as string : null;
                var given = message.TryGetValue("params", out var p) && p is Dictionary<string, object> map ? map : [];
                switch (method)
                {
                    case "initialize": Reply(id, Hello(given)); break;
                    case "ping": Reply(id, new Dictionary<string, object?>()); break;
                    case "tools/list": Reply(id, new Dictionary<string, object?> { ["tools"] = Tools.Select(Describe) }); break;
                    case "tools/call": Call(id, given); break;
                    default: Reply(id, null, (-32601, "Unknown method: " + method)); break;
                }
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException) { Reply(id, null, (-32700, "The message is not valid JSON.")); }
        }
    }

    private static readonly string[] Versions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private static object Hello(Dictionary<string, object> given) => new Dictionary<string, object?>
    {
        ["protocolVersion"] = given.TryGetValue("protocolVersion", out var asked) && Versions.Contains(asked as string) ? asked : Versions[0],
        ["capabilities"] = new Dictionary<string, object?> { ["tools"] = new Dictionary<string, object?>() },
        ["serverInfo"] = new Dictionary<string, object?> { ["name"] = "qareen", ["version"] = typeof(Bridge).Assembly.GetName().Version?.ToString(3) },
        ["instructions"] = "Qareen reads and improves the Revit file the user has open. Start with qareen_settings. Requests from qareen_do and qareen_sort wait for the user's approval in Revit; check qareen_status before reporting anything as done.",
    };

    private static object Describe(Tool tool) => new Dictionary<string, object?>
    {
        ["name"] = "qareen_" + tool.Name, ["description"] = tool.About,
        ["inputSchema"] = new Dictionary<string, object?>
        {
            ["type"] = "object",
            ["properties"] = tool.Input is null ? new Dictionary<string, object?>() : new Dictionary<string, object?> { [tool.Input] = new Dictionary<string, object?> { ["type"] = "string", ["description"] = tool.InputAbout } },
            ["required"] = tool.Input is null ? [] : new[] { tool.Input },
        },
        ["annotations"] = new Dictionary<string, object?> { ["readOnlyHint"] = tool.Ask is not (BridgeAsk.Do or BridgeAsk.Sort), ["openWorldHint"] = false },
    };

    private static void Call(object? id, Dictionary<string, object> given)
    {
        var name = given.TryGetValue("name", out var n) ? n as string : null;
        if (Tools.FirstOrDefault(t => "qareen_" + t.Name == name) is not { } tool) { Reply(id, null, (-32602, "Unknown tool: " + name)); return; }
        var text = tool.Input != null && given.TryGetValue("arguments", out var a) && a is Dictionary<string, object> map && map.TryGetValue(tool.Input, out var value) ? value as string ?? "" : "";
        var (answer, failed) = tool.Input != null && text.Trim().Length == 0 ? (Problem($"{tool.Input} is empty"), true) : Send(tool.Ask, text);
        Reply(id, new Dictionary<string, object?> { ["content"] = new[] { new Dictionary<string, object?> { ["type"] = "text", ["text"] = answer } }, ["isError"] = failed });
    }

    private static void Reply(object? id, object? result, (int Code, string Text)? error = null)
    {
        var message = new Dictionary<string, object?> { ["jsonrpc"] = "2.0", ["id"] = id };
        if (error is { } e) message["error"] = new Dictionary<string, object?> { ["code"] = e.Code, ["message"] = e.Text }; else message["result"] = result;
        Console.Out.Write(Json.Write(message) + "\n");
        Console.Out.Flush();
    }
}
