using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using Qareen.Core;
using Xunit;

namespace Qareen.Tests;

/// <summary>
/// Rules that must hold for any project, tried on thousands of invented ones. The seed is fixed, so a failure repeats.
/// QAREEN_FUZZ multiplies the number of tries for a long run.
/// </summary>
public class FuzzTests
{
    private static readonly int Times = int.TryParse(Environment.GetEnvironmentVariable("QAREEN_FUZZ"), out var n) && n > 0 ? n : 1;

    private static void Try(int count, int seed, Action<Random> check)
    {
        for (var i = 0; i < count * Times; i++)
            try { check(new Random(seed + i)); }
            catch (Exception error) { throw new InvalidOperationException($"Case {seed + i}: {error.GetType().Name} {error.Message}", error); }
    }

    private static T Pick<T>(Random r, IReadOnlyList<T> from) => from[r.Next(from.Count)];
    private static bool Often(Random r, double share) => r.NextDouble() < share;

    private static readonly string[] Words = "ارفع نزل افتح صدر اصدر أضف احذف لا الدور الأول الأرضي السطح الملحق مسقط الواجهة الشمالية جدول الأبواب باب نافذة 20 سم 3.60 م ٤٫٥٠ -0.45 04 A-101 wd 201 للمراجعة مكتملة الى = ، . و ب ل لل ال 9999999999999999999999 0 00 0.0 ــــ َُِّ pdf %$# \" \\ \n \t".Split(' ');

    private static string Mess(Random r, int most)
    {
        var text = new StringBuilder();
        for (var i = r.Next(most); i > 0; i--)
        {
            if (Often(r, 0.8)) text.Append(Pick(r, Words)).Append(Often(r, 0.85) ? " " : "");
            else text.Append((char)r.Next(1, 0xFFFF));
        }
        return text.ToString();
    }

    private static ProjectState Project(Random r)
    {
        string[] names = ["الدور الأرضي", "الدور الأول", "الدور الثاني", "السطح العلوي", "الملحق", "القبو", "Level 1", "Roof", "", "الصفر المعماري", "منسوب 3"];
        var levels = Enumerable.Range(0, r.Next(7)).Select(i => new LevelInfo("l" + i, Pick(r, names), Math.Round(r.NextDouble() * 30 - 5, 2))).ToList();
        var sheets = Enumerable.Range(0, r.Next(12)).Select(i => new PlanSheet("s" + i, Pick(r, ["01", "04", "A-101", "WD-201", "", "1", "٠٤"]), Pick(r, ["مسقط الدور الأول", "الواجهة الشمالية", "جدول الأبواب", "", "Plan"]), Pick(r, ["", "2 المساقط"]), Pick(r, ["", "مكتملة", "قيد العمل", "كلام"]), "")).ToList();
        return new ProjectState
        {
            ProjectKey = "p", IsFromTemplate = Often(r, 0.5), Levels = levels, Sheets = sheets, ViewRole = (ViewRole)r.Next(3), OpenSheetKey = Often(r, 0.5) ? "s0" : null,
            Elements = Enumerable.Range(0, r.Next(8)).Select(i => new Element("e" + i, Pick(r, ["D-01", "W-02", "", "x"]), Pick(r, ["باب غرفة", "جدار", null]), Pick(r, ["2 المساقط", null]), "نوع", Often(r, 0.2))).ToList(),
            Fields = [new("f", "عميل_اسم العميل", ""), new("g", "أرض_المساحة", "600")],
            Packages = Often(r, 0.5) ? [] : [new("02 - تسليم العميل", sheets.Select(s => s.Key).Take(3).ToList())],
        };
    }

    [Fact]
    public void Any_text_is_read_without_harm_and_always_the_same_way() => Try(6000, 1, r =>
    {
        var project = Project(r);
        var text = Mess(r, 12);
        var first = CommandLine.Read(text, project);
        Assert.True(first.Count <= 6);
        Assert.Equal(first.Select(s => (s.Kind, s.Title, s.Key, s.Metres)), CommandLine.Read(text, project).Select(s => (s.Kind, s.Title, s.Key, s.Metres)));
        foreach (var s in first)
        {
            Assert.False(s.Metres is { } m && (double.IsNaN(m) || double.IsInfinity(m)), text);
            Assert.False(string.IsNullOrWhiteSpace(s.Title));
            if (s.Kind is CommandKind.SetLevelHeight or CommandKind.RaiseLevel) Assert.Contains(project.Levels, l => l.Key == s.Key);
            if (s.Kind == CommandKind.OpenSheet) Assert.Contains(project.Sheets, x => x.Key == s.Key);
        }
        _ = CommandLine.Examples(project);
        _ = Assistant.Read(text, project, new Dictionary<string, string>());
        _ = Report.Write(text, text, "1.0.1", "2026");
        _ = Bridge.Read(text);
        var whole = ArabicSearch.Whole(text);
        Assert.Equal(whole, Bridge.Read(Bridge.Write(BridgeAsk.Do, whole)) is { } back ? back.Text : null);
    });

    [Fact]
    public void Anything_written_as_json_is_read_back() => Try(2000, 2, r =>
    {
        var map = new Dictionary<string, object?> { [Mess(r, 4)] = Mess(r, 8), ["n"] = r.NextDouble() * 1e9, ["list"] = new object?[] { null, true, Mess(r, 3), 5 } };
        using var json = JsonDocument.Parse(Json.Write(map));
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.Equal((double)map["n"]!, json.RootElement.GetProperty("n").GetDouble(), 1e-3);
    });

    private static Opening Door(Random r, int i)
    {
        var isDoor = Often(r, 0.6);
        double w = Pick(r, [700.0, 800, 900, 1000, 1205]), h = Pick(r, [2100.0, 2200, 2400]);
        string name = Pick(r, ["", "A-DO-02 باب خشب ", "D-01 ", "باب غرفة ", "Single ", "باب زجاج "]) + Pick(r, ["", $"{w / 10}×{h / 10}", $"{w}x{h}mm", "80×210", "٩٠×٢١٠", "90 x 210 2"]) + Pick(r, ["", " نسخة", " - Copy 2", " خشب"]);
        return new Opening("k" + i, isDoor, Pick(r, ["F1", "F2"]), name.Trim().Length == 0 ? "نوع " + i : name.Trim())
        {
            Code = Pick(r, ["", "", isDoor ? "D-01" : "G-01", "D-02", "d-02", "X1"]), Mark = Pick(r, ["", "5", "D-07", "D-01", "أ"]), Use = Pick(r, ["", "باب غرفة", "باب حمام"]),
            Width = Often(r, 0.9) ? w : null, Height = Often(r, 0.9) ? h : null, Count = r.Next(4), Nature = Pick(r, ["", "", "خشب"]), IsHeld = Often(r, 0.15),
        };
    }

    /// <summary>What Revit holds after the button was pressed.</summary>
    private static List<Opening> After(IReadOnlyList<Opening> all, OpeningPlan plan, bool merge)
    {
        var gone = merge ? plan.Merges.ToDictionary(m => m.From.Key, m => m.To.Key) : [];
        return all.Where(o => !gone.ContainsKey(o.Key)).Select(o => new Opening(o.Key, o.IsDoor, o.Family, merge ? o.Name : plan.Names.Where(n => n.Type.Key == o.Key).Select(n => n.Name).DefaultIfEmpty(o.Name).First())
        {
            Code = merge ? o.Code : plan.Codes.Where(c => c.Type.Key == o.Key).Select(c => c.Code).DefaultIfEmpty(o.Code).First(), Mark = merge ? o.Mark : plan.Marks.Where(c => c.Type.Key == o.Key).Select(c => c.Mark).DefaultIfEmpty(o.Mark).First(),
            Use = o.Use, Width = o.Width, Height = o.Height, Nature = o.Nature, IsHeld = o.IsHeld, Count = o.Count + all.Where(x => gone.TryGetValue(x.Key, out var to) && to == o.Key).Sum(x => x.Count),
        }).ToList();
    }

    [Fact]
    public void Doors_and_windows_settle_after_two_presses_and_nothing_drawn_is_lost() => Try(3000, 3, r =>
    {
        // Revit allows a name once in a family.
        var all = Enumerable.Range(0, r.Next(1, 14)).Select(i => Door(r, i)).GroupBy(o => (o.IsDoor, o.Family, o.Name.ToUpperInvariant())).Select(g => g.First()).ToList();
        var plan = OpeningRules.Plan(all);
        var gone = plan.Merges.Select(m => m.From.Key).ToHashSet();
        Assert.Equal(gone.Count, plan.Merges.Count);
        Assert.DoesNotContain(plan.Merges, m => gone.Contains(m.To.Key) || m.From.IsHeld || m.From.Nature != m.To.Nature || m.From.Family != m.To.Family || m.From.IsDoor != m.To.IsDoor);

        var merged = After(all, plan, true);
        Assert.Equal(all.Sum(o => o.Count), merged.Sum(o => o.Count));
        Assert.Empty(OpeningRules.Merges(merged));

        var named = After(merged, OpeningRules.Plan(merged), false);
        Assert.Equal(named.Count, named.GroupBy(o => (o.IsDoor, o.Family, o.Name.ToUpperInvariant())).Count());
        var coded = named.Where(o => o.Code.Length > 0).ToList();
        Assert.Equal(coded.Count, coded.Select(o => o.Code.ToUpperInvariant()).Distinct().Count());
        Assert.DoesNotContain(named, o => o.Count > 0 && o.HasSize && OpeningRules.Lies(o));

        var again = OpeningRules.Plan(named);
        Assert.True(again.Codes.Count == 0 && again.Marks.Count == 0 && again.Names.Count == 0, "Second press: " + string.Join(" | ", again.Codes.Select(c => c.Type.Name + "→" + c.Code).Concat(again.Names.Select(c => c.Type.Name + "→" + c.Name)).Concat(again.Marks.Select(c => c.Type.Mark + "→" + c.Mark))));
    });

    [Fact]
    public void Every_drawn_thing_of_a_sheet_lands_in_exactly_one_part() => Try(1500, 4, r =>
    {
        var lines = new List<string> { "0", "SECTION", "2", "ENTITIES" };
        void Put(params object[] pairs) { foreach (var p in pairs) lines.Add(Convert.ToString(p, CultureInfo.InvariantCulture)!); }
        var windows = r.Next(5);
        Put(0, "VIEWPORT", 67, 1, 10, 0, 20, 0, 40, 400, 41, 300, 69, 1, 12, 0, 22, 0, 45, 300);
        for (var w = 0; w < windows; w++) Put(0, "VIEWPORT", 67, 1, 10, r.Next(400), 20, r.Next(300), 40, r.Next(10, 300), 41, r.Next(10, 200), 69, w + 2, 12, w * 100000, 22, 0, 45, r.Next(100, 30000));
        var things = r.Next(1, 40);
        for (var t = 0; t < things; t++)
        {
            var paper = Often(r, 0.4);
            Put(0, Pick(r, ["LINE", "TEXT", "INSERT", "ARC", "HATCH", "LWPOLYLINE"])); if (paper) Put(67, 1);
            Put(10, r.Next(-1000, 500000), 20, r.Next(-9000, 9000), 10, r.Next(-1000, 500000), 20, r.Next(-9000, 9000), 230, Pick(r, [1, -1]), 8, "thing" + t + "!");
            if (Often(r, 0.2)) Put(0, "VERTEX", 10, 0, 20, 0, 8, "corner" + t + "!", 0, "SEQEND", 8, "0");
        }
        Put(0, "ENDSEC", 0, "EOF");
        var parts = DxfSheet.Split(lines);
        for (var t = 0; t < things; t++)
        {
            var home = parts.Where(p => p.Lines.Contains("thing" + t + "!")).ToList();
            if (home.Count == 0) { Assert.True(windows == 0 && parts[0].LeftOut > 0); continue; }
            Assert.Single(home);
            if (lines.Contains("corner" + t + "!")) Assert.Contains("corner" + t + "!", home[0].Lines);
        }
        Assert.All(parts, p => { Assert.True(p.Scale > 0 && !double.IsInfinity(p.Scale)); Assert.Equal("EOF", p.Lines[p.Lines.Count - 1]); Assert.Equal(0, p.Lines.Count % 2); });
    });

    [Fact]
    public void Labels_keep_their_order_and_their_gap() => Try(3000, 5, r =>
    {
        var wanted = Enumerable.Range(0, r.Next(1, 12)).Select(_ => r.NextDouble() * 500).OrderBy(y => y).ToList();
        double gap = r.Next(5, 60), min = 0, max = r.Next(20, 600);
        var got = SectionLayout.Spread(wanted, gap, min, max);
        var least = wanted.Count > 1 ? Math.Min(gap, (max - min) / (wanted.Count - 1)) : gap;
        for (var i = 1; i < got.Count; i++) Assert.True(got[i] - got[i - 1] >= least - 1e-6);
        Assert.True(got[0] >= min - 1e-6 && got[got.Count - 1] <= max + 1e-6);
    });

    [Fact]
    public void Official_names_are_unique_and_do_not_move_on_a_second_run() => Try(1500, 6, r =>
    {
        string[] names = ["غرفة نوم", "حمام", "مطبخ", "صالة", "باب غرفة", "نافذة", "درج", "كلام", "مغسلة", "دورة مياه", ""];
        var parts = Enumerable.Range(0, r.Next(1, 25)).Select(i => new Part("p" + i, (PartKind)r.Next(10), Pick(r, names)) { TypeKey = "t" + r.Next(5), TypeCode = Pick(r, ["", "D-02"]), Id = Pick(r, ["", "", "A-DO-01-01", "A-BR-01", "x"]), Order = r.Next(5), Level = Pick(r, ["a", "b"]), Exterior = Often(r, 0.3), IsCurtain = Often(r, 0.1), Emergency = Often(r, 0.1), Rooms = Often(r, 0.5) ? [] : ["p" + r.Next(5)], Host = Often(r, 0.2) ? "p1" : null, Width = r.NextDouble() * 2, Area = r.NextDouble() * 30 }).ToList();
        var plan = Mutamad.Name(parts);
        var ids = plan.Names.Where(n => n.Id.Length > 0).Select(n => n.Id.ToUpperInvariant()).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        _ = Mutamad.Check(plan);
        foreach (var n in plan.Names) { n.Part.Id = n.Id; n.Part.RelatedTo = n.RelatedTo; }
        Assert.DoesNotContain(Mutamad.Name(parts).Names, n => n.IsNew);
    });

    private static double Clear(IReadOnlyList<(double X, double Y)> ring, double x, double y, double wide)
    {
        double least = double.PositiveInfinity; var inside = false;
        for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
        {
            double ax = ring[i].X / wide, ay = ring[i].Y, bx = ring[j].X / wide, by = ring[j].Y, px = x / wide;
            if (ay > y != by > y && px < (bx - ax) * (y - ay) / (by - ay) + ax) inside = !inside;
            for (var t = 0.0; t <= 1; t += 0.02) least = Math.Min(least, Math.Sqrt(Math.Pow(ax + t * (bx - ax) - px, 2) + Math.Pow(ay + t * (by - ay) - y, 2)));
        }
        return inside ? least : -least;
    }

    [Fact]
    public void A_room_name_stands_inside_the_room_where_no_sampled_place_is_much_better() => Try(400, 7, r =>
    {
        // A star-shaped room: any corners, never crossing itself.
        double cx = r.Next(-9000, 9000), cy = r.Next(-9000, 9000);
        var ring = Enumerable.Range(0, r.Next(3, 12)).Select(_ => r.NextDouble() * Math.PI * 2).OrderBy(a => a).Select(a => { var far = 1 + r.NextDouble() * 9; return (X: cx + far * Math.Cos(a), Y: cy + far * Math.Sin(a)); }).ToList();
        if (RoomCentre.Widest([ring], 0.01) is not { } at) return;
        var clear = Clear(ring, at.X, at.Y, 2);
        Assert.True(clear > 0, $"outside {at}");
        double left = ring.Min(p => p.X), right = ring.Max(p => p.X), low = ring.Min(p => p.Y), high = ring.Max(p => p.Y);
        for (var i = 0; i < 60; i++) Assert.True(Clear(ring, left + r.NextDouble() * (right - left), low + r.NextDouble() * (high - low), 2) * 0.9 <= clear + 0.05);
    });

    [Fact]
    public void Every_corner_of_the_building_is_in_the_picture_and_one_touches_the_lens() => Try(3000, 8, r =>
    {
        var points = Enumerable.Range(0, r.Next(1, 30)).Select(_ => (r.NextDouble() * 60 - 30, r.NextDouble() * 40 - 2, r.NextDouble() * 60 - 30)).ToList();
        var hold = Often(r, 0.5);
        const double w = 0.55, h = 0.8, aspect = 16 / 9.0;
        var f = Lens.Frame(points, w, h, aspect, 0.06, 3, hold);
        Assert.Equal(aspect, (f.Right - f.Left) / (f.Top - f.Bottom), 1e-6);
        var most = 0.0;
        foreach (var (a, u, b) in points)
        {
            double depth = f.Back + b, x = (a - f.Side) / depth, y = (u - f.Rise) / depth;
            Assert.True(depth >= 3 - 1e-6 && Math.Abs(x) <= w + 1e-6 && Math.Abs(y) <= h + 1e-6);
            Assert.True(x >= f.Left - 1e-9 && x <= f.Right + 1e-9 && y >= f.Bottom - 1e-9 && y <= f.Top + 1e-9);
            most = Math.Max(most, Math.Max(Math.Max(Math.Abs(x) / w, Math.Abs(y) / h), 3 / depth));
        }
        // Not a step farther than needed.
        Assert.Equal(1, most, 1e-6);
        if (hold) Assert.Equal(0, f.Rise);
    });

    [Fact]
    public void Rows_hold_every_sheet_once_and_waste_no_more_than_six_in_a_row() => Try(400, 9, r =>
    {
        var sheets = Enumerable.Range(0, r.Next(1, 60)).Select(_ => Pick(r, [(42.0, 29.7), (84.1, 59.4), (118.9, 84.1), (29.7, 42.0)])).ToList();
        var rows = SheetRows.Best(sheets, 3);
        Assert.Equal(sheets.Count, rows.Sum()); Assert.DoesNotContain(rows, c => c < 1);
        double Score(IReadOnlyList<int> split) { double wide = 0, high = -3; var at = 0; foreach (var c in split) { var row = sheets.Skip(at).Take(c).ToList(); wide = Math.Max(wide, row.Sum(s => s.Item1) + 3 * (c - 1)); high += row.Max(s => s.Item2) + 3; at += c; } var used = sheets.Sum(s => s.Item1 * s.Item2); return (wide * high - used) / used + Math.Abs(Math.Log(wide / high / 1.7)); }
        var six = Enumerable.Range(0, (sheets.Count + 5) / 6).Select(i => Math.Min(6, sheets.Count - i * 6)).ToList();
        Assert.True(Score(rows) <= Score(six) + 1e-6, $"{Score(rows)} {Score(six)}");
    });
}
