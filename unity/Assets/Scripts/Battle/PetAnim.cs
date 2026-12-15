using System.Collections.Generic;
using UnityEngine;

namespace GuiQin.Battle
{
    // 神兽逐帧动画：把图集切成一帧一个 Sprite（按“站立高度 H”标定，使用时再乘 单位高度 / H）。待机循环由 BattleController.Update 驱动，
    // 攻击 / 技能 / 受击 / 闪避由 BattleController.PetPlay 插播（Playing=true 期间待机不动），播完回待机。
    public class PetAnim
    {
        public PetMeta M; public Sprite[] Frames; public bool Playing; public int Gen; public float K;
        // 独立待机，不改原图集编号、攻击/受击帧和技能释放点。
        static Sprite[] foxLoop, dragonLoop;
        float customIdleStep = .05f;
        Sprite[] customIdle;
        public bool HasCustomIdle => customIdle != null;
        static Sprite[] FoxIdle(PetMeta m)
        {
            if (foxLoop != null) return foxLoop;
            var texture = Resources.Load<Texture2D>("GuiQin/Art/idle_bs20");
            if (texture == null || texture.width != 1984 || texture.height != 1632) return null;
            // tools/fox_idle.py：原图 639×345，横向裁去左侧 111 像素，保留 416。
            float ppu = 240f * 639f / 416f * Art.PX / m.cw;
            var pivot = new Vector2((639f * m.ox / m.cw - 111f) / 416f, m.by / m.ch);
            var loop = new Sprite[64];
            for (int i = 0; i < loop.Length; ++i)
            {
                var rect = new Rect(i % 8 * 248 + 4, (7 - i / 8) * 204 + 3, 240, 199);
                loop[i] = Sprite.Create(texture, rect, pivot, ppu, 0, SpriteMeshType.FullRect);
            }
            return foxLoop = loop;
        }

        static Sprite[] DragonIdle(PetMeta m)
        {
            if (dragonLoop != null) return dragonLoop;
            var texture = Resources.Load<Texture2D>("GuiQin/Art/idle_ss_1227");
            if (texture == null || texture.width != 1984 || texture.height != 1788) return null;
            // tools/dragon_idle.py: source cell 522×448; crop x=69..453, add 16 px above.
            // Same world scale and foot anchor as the stock battle atlas.
            float ppu = 240f * 522f / 384f * Art.PX / m.cw;
            var pivot = new Vector2((522f * m.ox / m.cw - 69f) / 384f, 448f * m.by / m.ch / 464f);
            var loop = new Sprite[48];
            for (int i = 0; i < loop.Length; ++i)
                loop[i] = Sprite.Create(texture, new Rect(i % 8 * 248 + 4, (5 - i / 8) * 298 + 4, 240, 290),
                                        pivot, ppu, 0, SpriteMeshType.FullRect);
            return dragonLoop = loop;
        }

        float idleT; int idleI;
        static readonly Dictionary<string, Sprite[]> petCache = new Dictionary<string, Sprite[]>(), pfxCache = new Dictionary<string, Sprite[]>();

        public static PetAnim Create(PetMeta m, float unitH)
        {
            if (m == null || m.seq == null || !m.seq.ContainsKey("idle") || m.seq["idle"].Count == 0) return null;
            Sprite[] fr;
            if (!petCache.TryGetValue(m.sheet, out fr)) { fr = Cut(m); petCache[m.sheet] = fr; }
            if (fr == null) return null;
            var anim = new PetAnim { M = m, Frames = fr, K = unitH / m.H };
            if (m.sheet == "bp_ss_bs20") anim.customIdle = FoxIdle(m);
            else if (m.sheet == "bp_ss_1227")
            {
                anim.customIdle = DragonIdle(m);
                anim.customIdleStep = .07f;
            }
            return anim;
        }

        // 切格子：图片左上角是第 0 格，往右、往下数；Unity 的 Rect 原点在左下，所以行号要翻一下
        static Sprite[] Cut(PetMeta m)
        {
            var tex = Art.Tex(m.sheet); if (tex == null) return null;
            int cw = tex.width / m.cols, ch = tex.height / m.rows;
            float ppu = cw / (m.cw / Art.PX);                       // 一格在世界里 m.cw 个舞台像素宽（k = 1 时）
            var pivot = new Vector2(m.ox / m.cw, m.by / m.ch);
            var arr = new Sprite[m.cols * m.rows];
            for (int f = 0; f < arr.Length; f++)
            {
                int c = f % m.cols, r = f / m.cols;
                arr[f] = Sprite.Create(tex, new Rect(c * cw, (m.rows - 1 - r) * ch, cw, ch), pivot, ppu, 0, SpriteMeshType.FullRect);
            }
            return arr;
        }

        // 帝君图集左侧含挥斧本体，技能弹道只切出右侧火焰。
        internal const float EmperorFireCrop = 0.56f, SnakeFireCrop = 0.34f;

        public static Sprite[] Pfx(PfxMeta p, float cropRatio = 0f)
        {
            if (p == null || string.IsNullOrEmpty(p.sheet)) return null;
            var key = cropRatio > 0f ? p.sheet + "/trim" : p.sheet;
            Sprite[] fr; if (pfxCache.TryGetValue(key, out fr)) return fr;
            var tex = Art.Tex(p.sheet);
            if (tex != null)
            {
                int cw = tex.width / p.n; float ppu = cw / (p.cw / Art.PX); fr = new Sprite[p.n];
                int crop = Mathf.FloorToInt(cw * cropRatio);
                for (int i = 0; i < p.n; i++)
                {
                    // 朝右的火焰从裁切后的左侧中点发出。
                    var rect = new Rect(i * cw + crop, 0, cw - crop, tex.height);
                    fr[i] = Sprite.Create(tex, rect, new Vector2(0f, 0.5f), ppu, 0, SpriteMeshType.FullRect);
                }
            }
            pfxCache[key] = fr; return fr;
        }

        public Sprite Frame(int f) { return Frames[Mathf.Clamp(f, 0, Frames.Length - 1)]; }

        public Sprite IdleSprite(float dt)
        {
            if (customIdle != null)
            {
                idleT = (idleT + dt) % (customIdle.Length * customIdleStep);
                return customIdle[Mathf.Min((int)(idleT / customIdleStep), customIdle.Length - 1)];
            }
            var seq = M.seq["idle"]; idleT += dt;
            if (idleI >= seq.Count) idleI = 0;
            if (idleT >= seq[idleI][1] / 1000f) { idleT = 0f; idleI = (idleI + 1) % seq.Count; }
            return Frame((int)seq[idleI][0]);
        }
    }
}
