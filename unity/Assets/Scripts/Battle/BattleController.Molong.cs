using System.Collections;
using UnityEngine;

namespace GuiQin.Battle
{
    public partial class BattleController
    {
        // Art follows the approved five-pearl preview. Atlas dimensions/pivots are
        // deliberately checked so a missing or downscaled import uses the old VFX.
        const string MolongArt = "GuiQin/Art/molong_qk_";
        const float MolongAtlasFPS = 40f;
        const int MolongImpactOrder = 30002;
        const int MolongMerged = 25, MolongChargeA = 26, MolongChargeB = 27;
        static bool molongLoadAttempt;
        static Sprite[] molongBody, molongParts, molongStorm;
        static Material molongEmissive;

        static bool LoadMolong()
        {
            if (molongLoadAttempt) return molongStorm != null;
            molongLoadAttempt = true;
            var body = Resources.Load<Texture2D>(MolongArt + "body");
            var parts = Resources.Load<Texture2D>(MolongArt + "parts");
            var storm = Resources.Load<Texture2D>(MolongArt + "storm");
            var shader = Resources.Load<Shader>("GuiQin/Shaders/MolongLightning");
            if (body == null || body.width != 1320 || body.height != 200 ||
                parts == null || parts.width != 546 || parts.height != 312 ||
                storm == null || storm.width != 1648 || storm.height != 1708 ||
                shader == null || !shader.isSupported) return false;

            molongBody = MolongSprites(body, 5, 5, 1, 264, 200, 0, new Vector2(.5f, 0f), 264f * Art.PX / 227.2f);
            molongParts = MolongSprites(parts, 28, 7, 4, 78, 78, 0, new Vector2(.5f, .5f), 116f);
            // Reference preview crop (30,66)-(234,308), with the world ground
            // point (135.2,277.76). Lightning stays at the confirmed strike point.
            molongStorm = MolongSprites(storm, 55, 8, 7, 206, 244, 1, new Vector2(105.2f / 204f, 30.24f / 242f), 116f);
            molongEmissive = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return true;
        }

        static Sprite[] MolongSprites(Texture2D tex, int count, int cols, int rows,
            int cellW, int cellH, int gutter, Vector2 pivot, float ppu)
        {
            var a = new Sprite[count];
            for (int i = 0; i < count; ++i)
                a[i] = Sprite.Create(tex,
                    new Rect(i % cols * cellW + gutter, (rows - 1 - i / cols) * cellH + gutter,
                        cellW - 2 * gutter, cellH - 2 * gutter),
                    pivot, ppu, 0, SpriteMeshType.FullRect);
            return a;
        }

        static bool IsMolongCast(BU caster, string skill) =>
            skill == MolongSequence.Skill && caster?.V?.row == "pet" && caster.V.sprite == "b_ss_1221" &&
            caster.Pa?.M.sheet == "bp_ss_1221" && caster.Body != null && caster.BodyT != null;

        // Same five source poses and exact painted pearl sites as the approved preview.
        static readonly int[] MolongPoseIds = { 0, 4, 5, 6, 7 };
        static readonly Vector2[,] MolongPearls =
        {
            { new Vector2(160,39), new Vector2(183,84), new Vector2(160,119), new Vector2(83,144), new Vector2(63,102) },
            { new Vector2(142,53), new Vector2(173,93), new Vector2(164,131), new Vector2(92,150), new Vector2(56,120) },
            { new Vector2(158,38), new Vector2(176,80), new Vector2(148,125), new Vector2(80,141), new Vector2(53,108) },
            { new Vector2(147,29), new Vector2(169,79), new Vector2(162,126), new Vector2(78,147), new Vector2(51,103) },
            { new Vector2(142,26), new Vector2(181,80), new Vector2(177,126), new Vector2(86,152), new Vector2(59,109) }
        };
        static readonly Vector2[] MolongHeads =
        {
            new Vector2(101,62), new Vector2(99,83), new Vector2(104,64), new Vector2(76,53), new Vector2(67,48)
        };
        static readonly Vector2 MolongTiltX = new Vector2(.925f, -.380f);
        static readonly Vector2 MolongTiltY = new Vector2(.380f, .925f);

        sealed class MolongCastState
        {
            public SpriteRenderer Body, Merged;
            public SpriteRenderer[] Pearls;
            public LineRenderer[] Trails;
            public Transform Layer;
            public Sprite Idle;
            public Vector3 BodyLocal;
            public bool Flip;
            public int Gen;
            public float Mirror, Scale;
        }

        static float MolongProgress(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        static int MolongPoseAt(float t, out Vector2 drift)
        {
            float release = MolongSequence.Release;
            drift = Vector2.zero;
            if (t < .48f) return 0;
            if (t < .72f)
            {
                drift.x = 6f * MolongProgress(.48f, .72f, t);
                return 1;
            }
            if (t < release - .13f)
            {
                drift.x = 6f + 3f * MolongProgress(.72f, release - .13f, t);
                return 2;
            }
            if (t < release)
            {
                float k = MolongProgress(release - .13f, release, t);
                drift = new Vector2(Mathf.Lerp(9f, -3f, k), -k);
                return 3;
            }
            if (t < MolongSequence.Impact + .08f)
            {
                float k = MolongProgress(release, release + .06f, t);
                drift = new Vector2(Mathf.Lerp(-3f, -8f, k), Mathf.Lerp(-1f, -3f, k));
                return 4;
            }
            if (t < release + .56f)
            {
                drift = new Vector2(-8f, -3f) * (1f - MolongProgress(MolongSequence.Impact + .08f, release + .56f, t));
                return 3;
            }
            return t < release + .66f ? 2 : 0;
        }

        static Vector2 MolongToStage(Vector2 point, MolongCastState state) =>
            new Vector2(point.x * state.Mirror, point.y) * (state.Scale / 1.16f);
        static Vector2 MolongDrawPoint(Vector2 pixel) =>
            new Vector2((pixel.x - 132f) * 227.2f * 1.16f / 264f, (pixel.y - 200f) * 172.8f * 1.16f / 200f);

        static Vector2 MolongMouth(Vector2 origin, MolongCastState state) =>
            origin + MolongToStage(new Vector2(-117.4f, -156.7f), state);

        static Vector2 MolongOrbit(BU caster, MolongCastState state, int i, float t, out float depth)
        {
            int pose = MolongPoseAt(t, out var drift);
            Vector2 head = MolongHeads[pose];
            if (t > .68f && t < .76f)
                head = Vector2.Lerp(MolongHeads[1], MolongHeads[2], MolongProgress(.68f, .76f, t));
            float release = MolongSequence.Release;
            if (t > release - .16f && t < release - .095f)
                head = Vector2.Lerp(MolongHeads[2], MolongHeads[3],
                    MolongProgress(release - .16f, release - .095f, t));
            Vector2 origin = caster.Pos + caster.Off;
            Vector2 center = Vector2.Lerp(
                origin + MolongToStage(drift + MolongDrawPoint(head), state),
                MolongMouth(origin, state), MolongProgress(1.48f, 1.73f, t));
            float p = Mathf.InverseLerp(.97f, 1.72f, t);
            float spin = 2f * Mathf.PI * (.055f * MolongProgress(.68f, .97f, t) +
                .945f * Mathf.Lerp(p, Mathf.SmoothStep(0f, 1f, p), .27f));
            float theta = -1.72f + i * 2f * Mathf.PI / 5f + spin;
            depth = Mathf.Sin(theta);
            float radius = 35f * (1f - MolongProgress(1.15f, 1.72f, t));
            return center + MolongToStage((MolongTiltX * Mathf.Cos(theta) + MolongTiltY * (.73f * depth)) * radius, state);
        }

        MolongCastState BeginMolongPose(BU caster, BU target)
        {
            ResetMolongPose(caster);
            ResetKangFlip(caster);
            var state = new MolongCastState
            {
                Body = caster.Body, Idle = caster.Body.sprite, Flip = caster.Body.flipX, BodyLocal = caster.BodyT.localPosition,
                Scale = caster.Pa.K, Mirror = target.Pos.x > caster.Pos.x ? -1f : 1f, Gen = ++caster.Pa.Gen,
                Pearls = new SpriteRenderer[5], Trails = new LineRenderer[5]
            };
            caster.Pa.Playing = true;
            // The authored dragon is left-facing. Preserve the old renderer flip
            // for other actions; only this cast turns toward the actual target.
            state.Body.flipX = caster.BodyT.localScale.x * state.Mirror < 0f;
            var go = new GameObject("molong-qiankun-cast");
            state.Layer = go.transform;
            state.Layer.SetParent(root, false);
            state.Merged = SoulSprite(molongParts[MolongMerged]);
            state.Merged.transform.SetParent(state.Layer, false);
            for (int i = 0; i < state.Pearls.Length; ++i)
            {
                var pearl = state.Pearls[i] = SoulSprite(molongParts[i]);
                pearl.transform.SetParent(state.Layer, false);
                var trail = new GameObject("molong-pearl-trail").AddComponent<LineRenderer>();
                trail.transform.SetParent(state.Layer, false);
                trail.useWorldSpace = false;
                trail.sharedMaterial = molongEmissive;
                trail.positionCount = 5;
                trail.startWidth = .014f;
                trail.endWidth = .004f;
                trail.enabled = false;
                state.Trails[i] = trail;
            }
            caster.MolongCast = state;
            return state;
        }

        void ResetMolongPose(BU caster, MolongCastState only = null)
        {
            var state = caster?.MolongCast;
            if (state == null || (only != null && only != state)) return;
            caster.MolongCast = null;
            bool ownsPose = caster.Pa != null && caster.Pa.Gen == state.Gen;
            if (state.Body != null)
            {
                state.Body.flipX = state.Flip;
                if (ownsPose) state.Body.sprite = state.Idle;
            }
            if (caster.BodyT != null) caster.BodyT.localPosition = state.BodyLocal;
            if (ownsPose) caster.Pa.Playing = false;
            if (state.Layer != null)
            {
                state.Layer.gameObject.SetActive(false);
                Destroy(state.Layer.gameObject);
            }
        }

        bool MolongStillCasting(BU caster, MolongCastState state) => Active &&
            caster.Alive && state.Body != null && caster.BodyT != null && caster.MolongCast == state && caster.Pa != null && caster.Pa.Gen == state.Gen;

        void ShowMolongPose(BU caster, MolongCastState state, float t)
        {
            int pose = MolongPoseAt(t, out var drift);
            bool clean = t >= .59f && t < MolongSequence.RecoveryEnd;
            state.Body.sprite = clean ? molongBody[pose] : caster.Pa.Frame(MolongPoseIds[pose]);
            caster.BodyT.localPosition = state.BodyLocal + ToLocal(MolongToStage(drift, state));
            Vector2 origin = caster.Pos + caster.Off;
            int order = state.Body.sortingOrder;
            float merge = MolongProgress(1.655f, 1.747f, t);
            for (int i = 0; i < 5; ++i)
            {
                var pearl = state.Pearls[i];
                var trail = state.Trails[i];
                // Departure from exact baked sites; the same five pearls return at
                // their own sites after the cast, not as unrelated extra sprites.
                bool returning = t >= 2.44f && t < MolongSequence.RecoveryEnd;
                pearl.enabled = clean && (merge < 1f || returning);
                trail.enabled = false;
                if (!pearl.enabled) continue;
                Vector2 start = origin + MolongToStage(drift + MolongDrawPoint(MolongPearls[pose, i]), state);
                float take = MolongProgress(.641f + .015f * i, .988f + .006f * i, t);
                Vector2 end = MolongOrbit(caster, state, i, t, out float depth);
                Vector2 bend = Vector2.Lerp(start, end, .46f) + MolongToStage(new Vector2(-3, -13), state);
                float a = 1f - take;
                Vector2 pt = start * (a * a) + bend * (2f * a * take) + end * (take * take);
                pearl.sprite = molongParts[pose * 5 + i];
                pearl.transform.localPosition = ToLocal(returning ? start : pt);
                float scale = state.Scale * (returning ? 1f : Mathf.Lerp(1f, Mathf.Lerp(.57f, .74f, (1f + depth) / 2f), take));
                pearl.transform.localScale = new Vector3(scale, scale, 1f);
                float opacity = returning ? MolongProgress(2.44f, MolongSequence.RecoveryEnd, t) : (1f - merge) * Mathf.Lerp(1f, .92f + depth * .08f, take);
                pearl.color = new Color(1f, 1f, 1f, opacity);
                pearl.sortingOrder = !returning && take > .6f && depth < -.43f ? order - 1 : order + 2;
                if (!returning && take > .985f && merge < .55f && t > 1f)
                {
                    trail.enabled = true;
                    trail.sortingOrder = pearl.sortingOrder;
                    trail.startColor = new Color(.57f, .32f, .90f, .37f * opacity);
                    trail.endColor = new Color(.57f, .32f, .90f, 0f);
                    for (int j = 0; j < 5; ++j)
                        trail.SetPosition(j, ToLocal(MolongOrbit(caster, state, i, t - j * .012f, out _)));
                }
            }
            float releaseFade = 1f - MolongProgress(MolongSequence.Release, MolongSequence.Release + .062f, t);
            state.Merged.enabled = merge > 0f && releaseFade > 0f;
            if (state.Merged.enabled)
            {
                state.Merged.transform.localPosition = ToLocal(MolongMouth(origin, state));
                float s = state.Scale * Mathf.Lerp(.32f, .55f, merge) * Mathf.Lerp(.36f, 1f, releaseFade);
                state.Merged.transform.localScale = new Vector3(s, s, 1f);
                state.Merged.color = new Color(1f, 1f, 1f, merge * releaseFade);
                state.Merged.sortingOrder = order + 3;
            }
        }

        IEnumerator MolongCast(BU caster, BU target, bool expectedHit)
        {
            var state = BeginMolongPose(caster, target);
            bool handoff = false, charged = false;
            try
            {
                float t;
                for (t = MolongSequence.PreviewOffset; t < MolongSequence.Impact - MolongSequence.Leader
                    && MolongStillCasting(caster, state); t += Time.deltaTime)
                {
                    ShowMolongPose(caster, state, t);
                    if (!charged && t >= MolongSequence.Release)
                    {
                        charged = true;
                        if (expectedHit && target.Alive) StartCoroutine(MolongTargetCharge(target));
                    }
                    yield return null;
                }
                if (MolongStillCasting(caster, state))
                {
                    handoff = true;
                    StartCoroutine(MolongRecover(caster, state, t));
                }
            }
            finally { if (!handoff) ResetMolongPose(caster, state); }
        }

        IEnumerator MolongRecover(BU caster, MolongCastState state, float t)
        {
            try
            {
                for (; t < MolongSequence.RecoveryEnd && MolongStillCasting(caster, state); t += Time.deltaTime)
                { ShowMolongPose(caster, state, t); yield return null; }
            }
            finally { ResetMolongPose(caster, state); }
        }

        // Fixed to target, no projectile or caster-to-target line/position interpolation.
        IEnumerator MolongTargetCharge(BU target)
        {
            var art = SoulSprite(molongParts[MolongChargeA]);
            var mix = SoulSprite(molongParts[MolongChargeB]);
            art.sortingOrder = mix.sortingOrder = MolongImpactOrder - 1;
            float duration = MolongSequence.Impact - MolongSequence.Release;
            try
            {
                for (float t = 0f; t < duration + .068f && Active && target.Alive && art != null && mix != null; t += Time.deltaTime)
                {
                    Vector2 p = target.Pos + target.Off - Vector2.up * (target.H * .53f);
                    art.transform.localPosition = mix.transform.localPosition = ToLocal(p);
                    float k = Mathf.Clamp(target.H / 78f, .8f, 1.22f);
                    float s = k * Mathf.Lerp(.55f, 1f, MolongProgress(0f, .13f, t));
                    art.transform.localScale = mix.transform.localScale = new Vector3(s, s, 1f);
                    float m = MolongProgress(.037f, .142f, t);
                    float a = .91f * (.90f + .10f * Mathf.Cos(t * 100f)) * MolongProgress(0, .038f, t) *
                        (1f - MolongProgress(duration + .004f, duration + .068f, t));
                    art.color = new Color(1f, 1f, 1f, a * (1f - m));
                    mix.color = new Color(1f, 1f, 1f, a * m);
                    yield return null;
                }
            }
            finally
            {
                if (art != null) Destroy(art.gameObject);
                if (mix != null) Destroy(mix.gameObject);
            }
        }

        IEnumerator MolongStormVisual(BU target)
        {
            var lightning = SoulSprite(molongStorm[0]);
            lightning.sortingOrder = MolongImpactOrder;
            lightning.sharedMaterial = molongEmissive;
            float k = Mathf.Clamp(target.H / 78f, .83f, 1.22f);
            lightning.transform.localScale = new Vector3(k, k, 1f);
            lightning.transform.localPosition = ToLocal(target.Pos + target.Off);
            // This effect is scenery after contact: no target state, clocks,
            // camera or action queue are touched by the 1.3 s residual.
            try
            {
                for (float t = 0f; t < MolongSequence.Leader + MolongSequence.StormTail && Active && lightning != null; t += Time.deltaTime)
                {
                    lightning.sprite = molongStorm[Mathf.Min(molongStorm.Length - 1, (int)(t * MolongAtlasFPS))];
                    yield return null;
                }
            }
            finally { if (lightning != null) Destroy(lightning.gameObject); }
        }

        IEnumerator MolongReaction(BU target, BU caster, bool critical)
        {
            var body = target.Body;
            if (body == null || target.BodyT == null) { yield return new WaitForSeconds(MolongSequence.Reaction); yield break; }
            var shadow = target.Shadow;
            var shadowScale = shadow == null ? Vector3.one : shadow.transform.localScale;
            var shadowPos = shadow == null ? Vector3.zero : shadow.transform.localPosition;
            var baseline = target.Off;
            float side = target.Home.x > caster.Home.x ? 1f : -1f;
            float h = Mathf.Clamp(target.H / 78f, .83f, 1.22f);
            var spill = SoulSprite(body.sprite);
            spill.transform.SetParent(target.BodyT, false);
            spill.sharedMaterial = molongEmissive;
            bool reacted = false;
            float oldHold = target.HoldUntil, hold = Mathf.Max(oldHold, Time.time + .08f);
            target.HoldUntil = hold;
            try
            {
                for (float t = 0f; t < MolongSequence.Reaction && Active && body != null && target.Alive; t += Time.deltaTime)
                {
                    float press = 8.6f * (1f - MolongProgress(.08f, .176f, t));
                    float rebound = 5.5f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.08f, .235f, t));
                    float slide = (critical ? 14f : 12f) * MolongProgress(.08f, .176f, t) * (1f - MolongProgress(.136f, .28f, t));
                    float dy = (press - rebound) * h;
                    target.Off = baseline + new Vector2(side * slide * h, dy);
                    if (shadow != null)
                    {
                        shadow.transform.localPosition = shadowPos - ToLocal(new Vector2(0, dy));
                        float c = press / 8.6f;
                        shadow.transform.localScale = new Vector3(shadowScale.x * (1f + .056f * c),
                            shadowScale.y * (1f - .26f * c), shadowScale.z);
                    }
                    if (!reacted && t >= .08f)
                    {
                        reacted = true;
                        if (target.Pa != null) StartCoroutine(PetPlay(target, "hit", null));
                    }
                    if (spill != null)
                    {
                        spill.sprite = body.sprite; spill.flipX = body.flipX;
                        spill.sortingOrder = body.sortingOrder + 1;
                        spill.color = new Color(.65f, .61f, 1f, .46f * Mathf.Exp(-23f * t));
                    }
                    yield return null;
                }
            }
            finally
            {
                target.Off = baseline;
                if (target.HoldUntil == hold) target.HoldUntil = oldHold;
                if (shadow != null)
                {
                    shadow.transform.localPosition = shadowPos;
                    shadow.transform.localScale = shadowScale;
                }
                if (spill != null) Destroy(spill.gameObject);
            }
        }
    }
}
