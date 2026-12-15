using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using GuiQin;
using GuiQin.Quest;
using UnityEngine;

// 从仓库根目录执行 dotnet run --project tests/MapTraversal -c Release
// 仅传入空目录时输出逐点 CSV。所有报告坐标均为原始数据单位，不是舞台/屏幕像素。
System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
GameData.Load(new FileDataSource(Path.Combine(AppContext.BaseDirectory, "Data")));
var report = new List<string> { "地图ID,地图名称,格心可走数,出生点连通格,孤区数,孤区格心数,关键点,吸附数,关键点往返失败,抽样点,抽样往返失败,同格短移通过" };
var detail = new List<string> { "地图ID,地图名称,种类,原X,原Y,落点X,落点Y,去程,回程" };
var errors = new List<string>();
int totalPoints = 0, totalSamples = 0, totalSteps = 0;
foreach (var (id, d) in GameData.Maps)
{
    var m = new MapRuntime(id, d);
    var s = m.ToMap(d.start);
    int points = 0, snapped = 0, failed = 0, failedSamples = 0;
    bool Reaches(Vector2 a, Vector2 b)
    {
        if (Vector2.Distance(a,b) < 0.001f) return m.Inside(b);
        var path = m.FindPath(a,b);
        return path != null && path.Count > 0 && Vector2.Distance(path[^1], b) < 0.001f;
    }
    void Check(string key, float[] data)
    {
        if (data == null) return;
        var p = m.ToMap(data);
        points++;
        bool valid = m.Snap(p, out var dest);
        if (!m.Inside(p))
        {
            snapped++;
            errors.Add($"{id} {key}: 原始坐标不可走，请复核。");
        }
        bool there = valid && Reaches(s, dest), back = valid && Reaches(dest, s);
        if (!there || !back) failed++;
        detail.Add($"{id},{d.name},{key},{data[0]},{data[1]},{dest.x/m.Sc:F2},{dest.y/m.Sc:F2},{there},{back}");
    }
    Check("出生", d.start);
    foreach (var p in d.portals ?? new()) Check("传送:"+p.to, p.at);
    foreach (var p in d.npcs ?? new()) Check("NPC:"+p.id, p.at);
    foreach (var p in d.foes ?? new()) Check("敌人:"+p.stage, p.at);
    for (int i = 0; i < (d.slots?.Length ?? 0); i++) Check("塔守卫:"+(i+1), d.slots[i]);
    foreach (var (k, other) in GameData.Maps)
        foreach (var p in other.portals ?? new()) if (p.to == id) Check("到达:"+k, p.arrive);
    for (int j = 0; StoryBeats.At(j) != null; j++)
        if (StoryBeats.At(j).map == id) Check("任务:"+StoryBeats.At(j).qid, StoryBeats.At(j).at);

    // 8 向 A* 禁止切角，故 4 邻域洪泛与其连通性等价。逐个检查全部格心。
    Vector2 Center(int i) => new((i % m.Gw + .5f) * m.Cell, (i / m.Gw + .5f) * m.Cell);
    var open = new bool[m.Gw * m.Gh];
    for (int i = 0; i < open.Length; i++) open[i] = m.Inside(Center(i));
    var total = open.Count(v => v);
    List<int> Fill(int seed)
    {
        var cells = new List<int>();
        void Add(int i)
        {
            if (i < 0 || i >= open.Length || !open[i]) return;
            cells.Add(i);
            open[i] = false;
        }
        Add(seed);
        for (int j = 0; j < cells.Count; j++)
        {
            int i = cells[j];
            if (i % m.Gw > 0) Add(i-1);
            if (i % m.Gw < m.Gw-1) Add(i+1);
            Add(i-m.Gw); Add(i+m.Gw);
        }
        return cells;
    }
    if (!m.NearestCell(s, out int x, out int y)) throw new Exception(id + ": 无有效出生格");
    var main = Fill(x + y*m.Gw);
    int islands = 0;
    for (int i = 0; i < open.Length; i++)
    {
        if (!open[i]) continue;
        var cells = Fill(i);
        islands++;
        var p = Center(cells[cells.Count/2]);
        var there = Reaches(s,p); var back = Reaches(p,s);
        errors.Add($"{id}: 出现孤区，请核对是否为刻意隔离的区域。");
        detail.Add($"{id},{d.name},孤区{islands}共{cells.Count}格,{p.x/m.Sc:F2},{p.y/m.Sc:F2},,,{there},{back}");
    }
    if (id == "town")
    {
        // 三块原孤区各取一个内部格心和一个靠近连接处的点，必须双向走通，禁止通过 Snap 假通过。
        foreach (var (px, py) in new[] { (167.72f,1186.49f), (2851.31f,1372.85f), (43.48f,1339.72f),
            (86f,1300f), (248f,1180f), (2820f,1260f) })
        {
            var p = m.ToMap(px,py);
            bool there = m.Inside(p) && Reaches(s,p), back = m.Inside(p) && Reaches(p,s);
            if (!there || !back) errors.Add($"汉中郡 {px},{py} 往返失败。");
            detail.Add($"{id},{d.name},原孤区复核,{px},{py},,,{there},{back}");
        }
        // 路旁的树干、店铺仍须阻挡，不能为了连通而放开整片区域。
        foreach (var (px, py) in new[] { (120,1240), (360,1200), (2740,1300) })
        {
            bool blocked = !m.Inside(m.ToMap(px,py));
            if (!blocked) errors.Add($"汉中郡 {px},{py} 遮挡失效。");
            detail.Add($"{id},{d.name},障碍核对：{(blocked ? "仍阻挡" : "异常开放")},{px},{py},,,,");
        }
    }
    main.Sort();
    int samples = Math.Min(32, main.Count);
    for (int j = 0; j < samples; j++)
    {
        var p = Center(main[j*(main.Count-1)/Math.Max(1,samples-1)]);
        var there = Reaches(s,p); var back = Reaches(p,s);
        if (!there || !back) failedSamples++;
        detail.Add($"{id},{d.name},主区抽样{j+1},{p.x/m.Sc:F2},{p.y/m.Sc:F2},,,{there},{back}");
    }
    var near = new Vector2(s.x+1, s.y);
    bool step = m.Inside(near) && Reaches(s,near) && Reaches(near,s);
    if (step) totalSteps++;
    totalPoints += points; totalSamples += samples;
    if (!step || failed + failedSamples > 0) errors.Add($"{id}: 同格短移={step} 关键点失败={failed} 抽样失败={failedSamples}");
    report.Add($"{id},{d.name},{total},{main.Count},{islands},{total-main.Count},{points},{snapped},{failed},{samples},{failedSamples},{step}");
}
// 同一格内有一条宽度不足一个像素的不可走缝隙。两侧端点都合法，仍然不能直穿。
var testMap = new MapRuntime("short-step-test", new MapDef
{
    iw = 32, ih = 32,
    walk = new float[][][] { new float[][] { new float[] {0,0}, new float[] {32,0}, new float[] {32,32}, new float[] {0,32} } },
    blocks = new List<BlockDef> { new BlockDef { at = new float[] {4,8}, r = .2f } }
});
var left = new Vector2(1,8);
if (testMap.FindPath(left, new Vector2(2,8))?.Count != 1 ||
    testMap.FindPath(left, new Vector2(9,8)) != null ||
    testMap.FindPath(left, new Vector2(4,8)) != null ||
    testMap.FindPath(left, left)?.Count != 0)
    errors.Add("同格边界或窄障碍保护失败。");
foreach (var line in report) Console.WriteLine(line);
if (args.Length == 1)
{
    var dir = Directory.CreateDirectory(args[0]);
    if (dir.EnumerateFileSystemInfos().Any()) throw new Exception("请提供空目录。");
    File.WriteAllLines(Path.Combine(dir.FullName, "maps.csv"), report, System.Text.Encoding.UTF8);
    File.WriteAllLines(Path.Combine(dir.FullName, "points.csv"), detail, System.Text.Encoding.UTF8);
}
Console.WriteLine($"地图={GameData.Maps.Count}，关键点={totalPoints}，主区抽样={totalSamples}，同格短移通过={totalSteps}");
foreach (string error in errors) Console.Error.WriteLine(error);
return errors.Count == 0 ? 0 : 1;
