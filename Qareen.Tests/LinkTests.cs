using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Qareen.Core;
using Qareen.Revit;
using Xunit;

namespace Qareen.Tests;

/// <summary>QareenLink.exe against the listener that runs inside Revit, over a real pipe.</summary>
public class LinkTests
{
    private const string Sentence = "ارفع الدور الأول 20 سم";

    private static string Exe()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !Directory.Exists(Path.Combine(folder.FullName, "Qareen.Link"))) folder = folder.Parent;
        return Directory.GetFiles(Path.Combine(folder!.FullName, "Qareen.Link", "bin"), "QareenLink.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    private static (int Code, string Out) Run(string input, params string[] args)
    {
        var start = new ProcessStartInfo(Exe()) { RedirectStandardInput = true, RedirectStandardOutput = true, StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = new UTF8Encoding(false), UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        // A Revit that is really open on this computer must not answer.
        start.Environment["QAREEN_REVIT"] = Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        using var process = Process.Start(start)!;
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        var text = process.StandardOutput.ReadToEnd();
        Assert.True(process.WaitForExit(20000));
        return (process.ExitCode, text);
    }

    [Fact]
    public void Commands_and_mcp_reach_the_listener_and_arabic_arrives_whole()
    {
        var heard = new List<(BridgeAsk Ask, string Text)>();
        using (new BridgeServer((ask, text) =>
        {
            heard.Add((ask, text));
            return ask == BridgeAsk.Spares ? throw new InvalidOperationException("سبب") : Task.FromResult(Json.Write(new Dictionary<string, object?> { ["heard"] = text }));
        }))
        {
            var (code, text) = Run("", "do", Sentence, "04 مكتملة");
            Assert.Equal(0, code);
            Assert.Equal(Sentence + "\n04 مكتملة", JsonDocument.Parse(text).RootElement.GetProperty("heard").GetString());
            Assert.Equal((BridgeAsk.Do, Sentence + "\n04 مكتملة"), heard[0]);

            Assert.Contains(Sentence, Run(Sentence, "understand", "-").Out);
            Assert.Equal(1, Run("", "spares").Code);
            Assert.Equal(2, Run("", "do").Code);

            var lines = Run(string.Join("\n",
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-03-26","capabilities":{}}}""",
                """{"jsonrpc":"2.0","method":"notifications/initialized"}""",
                """{"jsonrpc":"2.0","id":"b","method":"tools/list"}""",
                "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"qareen_do\",\"arguments\":{\"sentences\":\"" + Sentence + "\"}}}",
                """{"jsonrpc":"2.0","id":4,"method":"tools/call","params":{"name":"qareen_delete"}}""",
                "not json") + "\n", "mcp").Out.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => JsonDocument.Parse(l).RootElement).ToList();
            Assert.Equal(5, lines.Count);
            Assert.Equal("2025-03-26", lines[0].GetProperty("result").GetProperty("protocolVersion").GetString());
            Assert.Equal("b", lines[1].GetProperty("id").GetString());
            Assert.Equal(7, lines[1].GetProperty("result").GetProperty("tools").GetArrayLength());
            Assert.False(lines[2].GetProperty("result").GetProperty("isError").GetBoolean());
            Assert.Contains(Sentence, lines[2].GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
            Assert.Equal(-32602, lines[3].GetProperty("error").GetProperty("code").GetInt32());
            Assert.Equal(-32700, lines[4].GetProperty("error").GetProperty("code").GetInt32());
        }
        System.Threading.Thread.Sleep(300);
        var (after, said) = Run("", "status");
        Assert.Equal(1, after);
        Assert.Contains("not listening", said);
    }
}
