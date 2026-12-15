using GuiQin.Net;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using GuiQin.Pets;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace GuiQin
{
    // 宠物面板（属性 / 资质 / 技能 / 列表，独立图鉴）和神兽使者（用神兽之魂兑换神兽、办神兽祭）。对应网页版 openPet / openEnvoy。
    // 面板里所有动作都走后端（pet.use / pet.exch / pet.rite / pet.gift），这里只负责画。
    public class PetUi
    {
        enum Mode { Pet, Envoy }

        readonly GameObject root; readonly RectTransform box;
        readonly Func<RoleState> getRole; readonly Func<string, string, Task<string>> run; readonly Action<string> toast;
        Mode mode; string tab = "attr", sel = "fox"; bool busy;

        public bool Visible { get { return root.activeSelf; } }

        // run(cmd, id)：发给后端并把结果合进角色，返回要提示的文字
        public PetUi(Transform parent, Func<RoleState> role, Func<string, string, Task<string>> run, Action<string> toast)
        {
            getRole = role; this.run = run; this.toast = toast;
            var dim = Ui.Box("petUi", parent, WebUi.Dim); root = dim.gameObject;
            Ui.Anchor(dim.rectTransform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var panel = Ui.Box("box", dim.transform, Color.white); box = panel.rectTransform;
            WebUi.At(box, 24, 110, 672, 1060);
            root.SetActive(false);
        }

        public void Open() { mode = Mode.Pet; catalog = false; skill = 0; listOffset = 0; tab = "attr"; sel = PetService.ActiveId(getRole()); root.SetActive(true); Draw(); }
        public void OpenEnvoy() { mode = Mode.Envoy; root.SetActive(true); Draw(); }
        public void Close() { root.SetActive(false); }

        // ---------------- 小工具 ----------------
        static JToken Quality(int q) { return GameData.Raw["petQuality"][q.ToString()]; }
        static Color QColor(int q) { return WebUi.C((string)Quality(q)["color"]); }
        static string Show(JToken dx) { var s = dx["show"] != null ? (string)dx["show"] : null; return s != null && Art.Has(s) ? s : (string)dx["sprite"]; }

        Text T(string text, int size, float x, float y, float w, float h, Color? color = null, TextAnchor a = TextAnchor.UpperLeft)
        {
            var t = Ui.Label("t", box, text, size, color ?? WebUi.Text, a); t.supportRichText = true; t.lineSpacing = 1.15f;
            WebUi.At(t.rectTransform, x, y, w, h); return t;
        }

        Image Pic(string key, float x, float y, float w, float h)
        {
            var im = WebUi.Icon("pic", box, key); WebUi.At(im.rectTransform, x, y, w, h); return im;
        }

        Button B(string label, int size, float x, float y, float w, float h, Color top, Color bottom, Action click, bool on = false)
        {
            var b = Ui.Btn("b_" + label, box, label, size, Color.clear, () => { if (!busy) click(); });
            WebUi.Dress(b.image, top, bottom, on ? WebUi.Amber : WebUi.Gold, 8);
            b.GetComponentInChildren<Text>().color = on ? WebUi.Light : WebUi.Text;
            WebUi.At((RectTransform)b.transform, x, y, w, h); return b;
        }

        Button Tone(string label, int size, float x, float y, float w, float h, bool red, Action click)
        {
            var b = B(label, size, x, y, w, h, red ? WebUi.Red : WebUi.C("#3b2a5c"), red ? WebUi.C("#5a1418") : WebUi.C("#1d1433"), click);
            b.GetComponentInChildren<Text>().color = WebUi.Light; return b;
        }

        void Clear() { for (int i = box.childCount - 1; i >= 0; i--) { var child = box.GetChild(i).gameObject; child.SetActive(false); UnityEngine.Object.Destroy(child); } }

        async void Do(string cmd, string id)
        {
            if (busy) return; busy = true;
            try { string msg = await run(cmd, id); if (!string.IsNullOrEmpty(msg)) toast(msg); }
            finally { busy = false; }
            if (Visible)
            {
                if (cmd == PetCmd.Gift && getRole()?.ssGift == true)
                {
                    sel = PetService.ActiveId(getRole()); skill = 0;
                }
                Draw();
            }
        }

        void Header(string title)
        {
            var t = T(title, 34, 0, 8, 672, 52, null, TextAnchor.MiddleCenter); WebUi.Title(t);
            var line = Ui.Box("divider", box, WebUi.C("#e2b04a73")); line.raycastTarget = false; WebUi.At(line.rectTransform, 0, 66, 672, 1);
            var close = WebUi.Close(box, Close); WebUi.At((RectTransform)close.transform, 618, 12, 40, 40);
        }

        void Draw()
        {
            Clear();
            bool envoy = mode == Mode.Envoy;
            WebUi.Dress(box.GetComponent<Image>(), envoy ? WebUi.Purple : Cream,
                envoy ? WebUi.C("#140d24") : Cream, envoy ? WebUi.Gold : Color.clear, 12);
            if (envoy) DrawEnvoy(); else DrawPet();
        }

        // 仅“设为出战”提交 pet.use；浏览和图鉴各有自己的选中项。
        bool catalog;
        string preview;
        int skill;
        float listOffset, dexOffset;
        static Color Ink => WebUi.C("#713718");
        static Color Tea => WebUi.C("#915534");
        static Color Leaf => WebUi.C("#477724");
        static Color Orange => WebUi.C("#b74912");
        static Color Cream => WebUi.C("#fff4e4");
        static Color Peach => WebUi.C("#f9dfc5");
        static Color Chosen => WebUi.C("#ffbc77");

        Text Line(string label, float x, float y, float w, float h, int size = 24,
            Color? color = null, TextAnchor align = TextAnchor.MiddleLeft, Transform parent = null)
        {
            var t = Ui.Label("label", parent ?? box, label ?? "", size, color ?? Ink, align);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Math.Min(17, size);
            t.resizeTextMaxSize = size;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            WebUi.At(t.rectTransform, x, y, w, h);
            return t;
        }

        void Tile(float x, float y, float w, float h, Color color, int round = 12, Transform parent = null)
        {
            var tile = WebUi.Gradient("tile", parent ?? box, color, color, round);
            WebUi.At(tile.rectTransform, x, y, w, h);
        }

        Button Key(string text, float x, float y, float w, float h, Action click, bool on = false,
            int size = 24, Transform parent = null)
        {
            var b = Ui.Btn("key_" + text, parent ?? box, text, size, Color.clear, () => { if (!busy) click(); });
            var bg = on ? Chosen : Peach;
            WebUi.Dress(b.image, bg, bg, Color.clear, 14);
            b.GetComponentInChildren<Text>().color = Ink;
            WebUi.At((RectTransform)b.transform, x, y, w, h);
            return b;
        }

        void Portrait(JToken dx)
        {
            void Oval(float x, float y, float w, float h, string tint)
            {
                var im = Ui.Box("halo", box, WebUi.C(tint));
                im.sprite = WebUi.Circle(); im.raycastTarget = false;
                WebUi.At(im.rectTransform, x, y, w, h);
            }
            Oval(201, 77, 270, 270, "#dcebe1");
            Oval(211, 87, 250, 250, "#edf3e8");
            Oval(209, 301, 254, 28, "#91553422");
            Oval(239, 305, 194, 19, "#91553429");
            Pic(Show(dx), 158, 71, 356, 260);
        }

        void DrawPet()
        {
            var role = getRole();
            if (role == null) { Close(); return; }
            string active = PetService.ActiveId(role);
            var all = PetService.AllIds();
            var owned = all.Where(id => PetService.Owned(role, id)).ToList();
            if (!owned.Contains(sel)) sel = active ?? owned.FirstOrDefault();
            Key("‹", 16, 10, 72, 60, () => { if (catalog) { catalog = false; Draw(); } else Close(); }, false, 42);
            Line(catalog ? "宠物图鉴" : "宠物", 176, 6, 320, 66, 38, Ink, TextAnchor.MiddleCenter);
            if (catalog)
            {
                Line(owned.Count + " / " + all.Count, 512, 10, 136, 60, 24, Leaf, TextAnchor.MiddleRight);
                DrawCatalog(role, all);
                return;
            }
            Key("图鉴", 528, 10, 128, 60, () => { catalog = true; preview = sel ?? all.FirstOrDefault(); dexOffset = 0; Draw(); });
            var dx = PetService.Dex(sel);
            if (dx != null)
            {
                Portrait(dx);
                Line((string)dx["name"], 26, 330, 227, 58, 32);
                Line((string)dx["kind"] + "  Lv." + role.lv, 254, 330, 230, 58, 20, Tea);
                if (sel == active) Line("已出战", 486, 330, 158, 58, 25, Leaf, TextAnchor.MiddleRight);
                else Key("设为出战", 488, 327, 162, 60, () => Do(PetCmd.Use, sel), true);
            }
            else
            {
                Line("还没有同行的宠物", 26, 140, 620, 60, 32, Ink, TextAnchor.MiddleCenter);
                Line("完成「雨后无名」，向村长告别后，玄晶天狐就会加入。", 52, 206, 568, 90, 23, Tea, TextAnchor.MiddleCenter);
            }
            string[] ids = { "attr", "growth", "skill", "list" }, names = { "属性", "资质", "技能", "列表" };
            Tile(16, 396, 640, 72, Peach);
            for (int i = 0; i < ids.Length; i++)
            {
                string page = ids[i];
                Key(names[i], 21 + 158*i, 401, 156, 62, () => { tab = page; Draw(); }, tab == page, 27);
            }
            if (tab == "list") DrawList(owned, active);
            else if (dx == null) Line(tab == "skill" ? "宠物加入后可查看技能" : "前往图鉴，查看宠物与获取方式", 24, 622, 624, 90, 25, Tea, TextAnchor.MiddleCenter);
            else if (tab == "skill") DrawSkills(dx);
            else if (tab == "growth") DrawGrowth(dx);
            else DrawStats(role, dx);
            if (!role.ssGift && (tab == "list" || dx == null))
                Key("领取神兽体验福利", 116, 970, 440, 66, () => Do(PetCmd.Gift, null), true);
        }

        void DrawStats(RoleState role, JToken dx)
        {
            var s = PetService.Stats(role, sel);
            var bond = PetService.BondOf(role);
            Line("亲密度 · " + bond.name, 32, 490, 392, 52, 28);
            Line(bond.n + (bond.to > 0 ? " / " + bond.to : "  已满阶"), 406, 490, 230, 52, 24, Leaf, TextAnchor.MiddleRight);
            float pct = bond.to > 0 ? Mathf.Clamp01((bond.n-bond.from)/(float)(bond.to-bond.from)) : 1f;
            Tile(32, 552, 608, 16, Peach, 8);
            if (pct > 0) Tile(32, 552, 608*pct, 16, WebUi.C("#86ab36"), 8);
            Line("出战获胜 +1 · 全宠共享 · 气血与双攻 +" + (bond.i*3) + "%", 32, 576, 608, 52, 21, Tea);
            string[] labels = { "气血上限", "法力", "物攻", "法攻", "物防", "法防", "速度", "品质" };
            string[] values = { s.maxHp.ToString(), PetService.CurrentMana(role, sel) + "/" + s.maxMp, s.atk.ToString(),
                s.matk.ToString(), s.def.ToString(), s.mdef.ToString(), s.spd.ToString(), (string)Quality((int)dx["q"])["name"] };
            for (int i = 0; i < labels.Length; i++)
            {
                float x = 24 + (i%2)*318, y = 642 + i/2*96;
                Tile(x, y, 306, 82, WebUi.C("#fbe7d2"));
                Line(labels[i], x+17, y, 120, 82, 23, Tea);
                Line(values[i], x+134, y, 155, 82, 27, Orange, TextAnchor.MiddleRight);
            }
        }

        void DrawGrowth(JToken dx)
        {
            var grow = GameData.Raw["grow"]; var mult = PetService.Mult(sel);
            Line("属性", 32, 481, 142, 53);
            Line("成长倍率", 194, 481, 170, 53, 23, Tea, TextAnchor.MiddleCenter);
            Line("每级基础增量", 390, 481, 242, 53, 23, Tea, TextAnchor.MiddleRight);
            string[] labels = { "气血", "法力", "物攻", "法攻", "物防", "法防", "速度" };
            string[] keys = { "hp", "mp", "atk", "matk", "def", "mdef", "spd" };
            string[] factors = { "hp", null, "atk", "atk", "def", "def", "spd" };
            for (int i = 0; i < keys.Length; i++)
            {
                float y = 536 + 56*i;
                float k = factors[i] == null ? 1f : (float?)mult[factors[i]] ?? 1f;
                float add = factors[i] == null ? PetService.MaxMana(2)-PetService.MaxMana(1) : (float)grow[keys[i]] * k;
                Tile(32, y, 608, 2, Peach, 0);
                Line(labels[i], 32, y, 142, 56);
                Line(factors[i] == null ? "固定" : "× " + k.ToString("0.##"), 194, y, 170, 56, 24, Tea, TextAnchor.MiddleCenter);
                Line("+" + add.ToString("0.##"), 390, y, 242, 56, 26, Leaf, TextAnchor.MiddleRight);
            }
            string source = dx["mult"] == null ? "灵兽通用倍率" : "本神兽倍率";
            Line("随主人升级，按主人基础成长 × " + source + "计算。法力全宠固定成长。以上未计亲密度与取整，资质不可单独培养。",
                32, 937, 608, 106, 21, Tea);
        }

        void DrawSkills(JToken dx)
        {
            var entries = new List<(string name, string cost, string desc, bool passive)>();
            void Active(string id)
            {
                if (string.IsNullOrEmpty(id) || id == "ss_hit" || id == "bite") return;
                var data = GameData.Raw["skills"][id]; if (data == null) return;
                int mp = PetService.ManaCost(id, (int?)data["mp"] ?? 0);
                int cd = (int?)data["cd"] ?? 0;
                entries.Add(((string)data["name"], "主动 · " + mp + " 法力" + (cd > 0 ? " · 冷却 " + cd + " 回合" : ""),
                    (string)data["desc"] ?? (string)data["des"] ?? "", false));
            }
            if (dx["act"] != null) foreach (var a in dx["act"]) Active((string)a[0]);
            else if (dx["skills"] != null) foreach (var a in dx["skills"]) Active((string)a);
            if (dx["pasList"] != null) foreach (var a in dx["pasList"]) entries.Add(((string)a[0], "天生 · 被动", (string)a[1], true));
            skill = Mathf.Clamp(skill, 0, Math.Max(0, entries.Count-1));
            int start = skill / 8 * 8;
            for (int i = 0; i < 8; i++)
            {
                int index = start+i;
                float x = 24+i%4*158, y = 496+i/4*154;
                if (index >= entries.Count) { Tile(x, y, 148, 144, WebUi.C("#f6e4d1")); continue; }
                var e = entries[index];
                Key("", x, y, 148, 144, () => { skill = index; Draw(); }, index == skill);
                var seal = Ui.Box("seal", box, e.passive ? WebUi.C("#c45a38") : WebUi.C("#dc7731"));
                seal.sprite = WebUi.Circle(); seal.raycastTarget = false; WebUi.At(seal.rectTransform, x+34, y+10, 80, 80);
                // 狐火与复生直接截取各自特效的一帧，不在每次点击时创建 Sprite。
                var texture = sel == "fox" ? Art.Tex(e.passive ? "fx_revive" : "fx_foxfire_ground") : null;
                if (texture != null)
                {
                    var icon = Ui.Rect("effect", box).gameObject.AddComponent<RawImage>();
                    icon.raycastTarget = false;
                    icon.texture = texture;
                    icon.uvRect = e.passive ? new Rect(.75f,.5f,.25f,.5f) : new Rect(2f/6,0,1f/6,1);
                    WebUi.At(icon.rectTransform, x+34, y+9, 80, 80);
                }
                else Line(e.name.Substring(0,1), x+34, y+10, 80, 80, 43, Cream, TextAnchor.MiddleCenter);
                Line(e.name, x+4, y+92, 140, 45, 22, Ink, TextAnchor.MiddleCenter);
            }
            if (entries.Count == 0) { Line("暂无技能", 32, 848, 608, 64, 26, Tea, TextAnchor.MiddleCenter); return; }
            var selected = entries[skill];
            Line(selected.name, 32, 808, 260, 52, 29);
            Line(selected.cost, 287, 808, 350, 52, 21, Tea, TextAnchor.MiddleRight);
            Tile(32, 865, 608, 2, Peach, 0);
            Line(selected.desc, 32, 875, 608, entries.Count > 8 ? 90 : 150, 23);
            if (entries.Count > 8)
            {
                if (start > 0) Key("上一页", 32, 976, 180, 62, () => { skill = start-8; Draw(); });
                Line((start/8+1) + " / " + ((entries.Count+7)/8), 234, 976, 204, 62, 21, Tea, TextAnchor.MiddleCenter);
                if (start+8 < entries.Count) Key("下一页", 460, 976, 180, 62, () => { skill = start+8; Draw(); });
            }
        }

        RectTransform Scroll(float y, float height, float length, bool dex)
        {
            var view = Ui.Box("viewport", box, Color.clear);
            WebUi.At(view.rectTransform, 24, y, 624, height);
            view.gameObject.AddComponent<RectMask2D>();
            var scroll = view.gameObject.AddComponent<ScrollRect>();
            var content = Ui.Rect("content", view.transform);
            content.pivot = Vector2.up;
            WebUi.At(content, 0, 0, 624, Math.Max(height, length));
            content.anchoredPosition = new Vector2(0, Mathf.Clamp(dex ? dexOffset : listOffset, 0, Math.Max(0, length-height)));
            scroll.viewport = view.rectTransform; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 40;
            scroll.onValueChanged.AddListener(_ => {
                if (dex) dexOffset = content.anchoredPosition.y;
                else listOffset = content.anchoredPosition.y;
            });
            return content;
        }

        void DrawList(List<string> ids, string active)
        {
            if (ids.Count == 0) { Line("还没有宠物", 24, 600, 624, 72, 26, Tea, TextAnchor.MiddleCenter); return; }
            var parent = Scroll(486, getRole().ssGift ? 548 : 460, ids.Count*118, false);
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i]; var dx = PetService.Dex(id); float y = i*118;
                Key("", 0, y, 624, 108, () => { sel = id; skill = 0; Draw(); }, id == sel, 22, parent);
                var im = WebUi.Icon("portrait", parent, Show(dx)); WebUi.At(im.rectTransform, 12, y+5, 110, 98);
                Line((string)dx["name"], 136, y+5, 300, 54, 27, Ink, TextAnchor.MiddleLeft, parent);
                Line((string)dx["kind"], 136, y+57, 350, 43, 20, Tea, TextAnchor.MiddleLeft, parent);
                Line(id == active ? "已出战" : id == sel ? "当前查看" : "查看", 446, y, 156, 108, 23, id == active ? Leaf : Tea, TextAnchor.MiddleRight, parent);
            }
        }

        void DrawCatalog(RoleState role, List<string> ids)
        {
            if (ids.Count == 0) return;
            var pet = PetService.Dex(preview);
            Portrait(pet);
            Line((string)pet["name"], 28, 332, 300, 56, 30);
            bool known = PetService.Owned(role, preview);
            Line(known ? "已拥有" : "未获得", 394, 332, 244, 56, 24, known ? Leaf : Tea, TextAnchor.MiddleRight);
            Line((string)pet["kind"] + " · " + (string)Quality((int)pet["q"])["name"] + "　" + (string)pet["desc"], 28, 392, 616, 98, 21);
            string how = preview == "fox" ? "完成主线「雨后无名」" : (string)pet["how"] + (PetService.IsSs(preview) ? "" : "（暂未开放）");
            Line("获得途径：" + how, 28, 492, 616, 64, 21, Tea);
            var parent = Scroll(568, 466, (ids.Count+3)/4*150, true);
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i]; var dx = PetService.Dex(id); bool own = PetService.Owned(role, id);
                float x = i%4*157, y = i/4*150;
                Key("", x, y, 150, 142, () => { preview = id; Draw(); }, id == preview, 20, parent);
                var pic = WebUi.Icon("dex", parent, Show(dx)); WebUi.At(pic.rectTransform, x+15, y+5, 120, 94);
                if (!own) pic.color = new Color(.3f,.25f,.2f,.6f);
                Line(own ? (string)dx["name"] : "？？？", x+4, y+99, 142, 40, 21, Ink, TextAnchor.MiddleCenter, parent);
            }
        }

        // ---------------- 神兽使者 ----------------
        void DrawEnvoy()
        {
            var role = getRole();
            int have = 0; if (role.bag != null) role.bag.items.TryGetValue("ss_soul", out have);
            int cost = (int)GameData.Raw["ssCost"], rite = (int)GameData.Raw["ssRite"]["coin"];
            Header("神兽使者");
            T("神兽之魂 <color=#ffd56a>" + have + "</color>　银两 <color=#ffd56a>" + role.coin.ToString("N0") + "</color>", 20, 0, 80, 672, 34, null, TextAnchor.MiddleCenter);
            var ids = PetService.AllIds().Where(PetService.IsSs).ToList();
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i]; var dx = PetService.Dex(id); bool own = PetService.Owned(role, id); float y = 128 + i * 106;
                var bg = WebUi.Gradient("row", box, WebUi.C("#22183a"), WebUi.C("#120c20"), 10); WebUi.At(bg.rectTransform, 20, y, 632, 98);
                Pic(Show(dx), 30, y + 4, 90, 90);
                T((string)dx["name"] + "  <size=14><color=#a99db4>" + (string)dx["kind"] + "</color></size>", 20, 134, y + 10, 340, 28, QColor((int)dx["q"]));
                T(own ? "<color=#8ff08a>已拥有</color>" : "需要神兽之魂 ×" + cost, 15, 134, y + 46, 340, 24, WebUi.Muted);
                var b = Tone(own ? "已拥有" : "兑换", 22, 500, y + 22, 140, 54, !own, () => Do(PetCmd.Exchange, id));
                b.interactable = !own && have >= cost;
            }
            float by = 128 + ids.Count * 106 + 8;
            Tone("办神兽祭　银两 " + rite, 24, 150, by, 372, 60, true, () => Do(PetCmd.Rite, null)).interactable = role.coin >= rite;
            T("神兽祭：奉上祭品，天神会赐下 " + (int)GameData.Raw["ssRite"]["min"] + "~" + (int)GameData.Raw["ssRite"]["max"] + " 枚神兽之魂。（原作兑换需要 99 枚，演示版 " + cost + " 枚）", 14, 30, by + 68, 612, 50, WebUi.Muted, TextAnchor.UpperCenter);
        }
    }
}
