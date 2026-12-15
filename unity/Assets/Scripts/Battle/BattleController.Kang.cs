using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace GuiQin.Battle
{
    public partial class BattleController
    {
        // Transparent layers from bp_ss_1227 poses 0/4–7, pd_ss_1227 spirit
        // and pfx_ss_1227 cells 4–6. No target or battle background baked in.
        static Sprite[] kangFrames;
        static bool LoadKang()
        {
            if (kangFrames != null) return true;
            var tex = Resources.Load<Texture2D>("GuiQin/Art/kang_jade");
            if (tex == null || tex.width != 2048 || tex.height != 1984) return false;
            var frames = new Sprite[62];
            for (int i = 0; i < frames.Length; ++i)
            {
                Vector2 pivot = i < 40 ? new Vector2(110, 24) :
                    i < 58 ? new Vector2(102, 110) : i < 61 ? new Vector2(232, 124) : new Vector2(128, 124);
                frames[i] = Sprite.Create(tex, new Rect(i % 8 * 256 + 2, (7 - i / 8) * 248 + 2, 252, 244),
                    new Vector2((pivot.x - 2) / 252, (pivot.y - 2) / 244), Art.PX, 0, SpriteMeshType.FullRect);
            }
            kangFrames = frames;
            return true;
        }

        static Vector2 KangPoint(BU tgt) => tgt.Pos + tgt.Off - Vector2.up * (tgt.H * .48f);

        static void ResetKangFlip(BU caster)
        {
            if (caster.KangFlip.HasValue && caster.Body != null) caster.Body.flipX = caster.KangFlip.Value;
            caster.KangFlip = null;
        }

        IEnumerator KangCast(BU caster, List<BU> targets)
        {
            if (targets == null || targets.Count == 0 || caster.Body == null) yield break;
            ResetKangFlip(caster);
            var pet = caster.Pa;
            int gen = ++pet.Gen;
            pet.Playing = true;
            var body = caster.Body;
            bool recovering = false;
            caster.KangFlip = body.flipX;
            float side = targets[0].Pos.x >= caster.Pos.x ? 1f : -1f;
            body.flipX = caster.BodyT.localScale.x * side < 0;
            try
            {
                for (float t = 0; t < 1.2f && body != null && pet.Gen == gen; t += Time.deltaTime)
                {
                    body.sprite = kangFrames[Mathf.Min(23, (int)(20 * t))];
                    yield return null;
                }
                if (body == null || pet.Gen != gen) yield break;
                Vector2 origin = caster.Pos + caster.Off + new Vector2(side * 102, -162) * pet.K;
                foreach (var tgt in targets) StartCoroutine(KangDive(origin, KangPoint(tgt), pet.K));
                for (float t = 0; t < .26f && body != null && pet.Gen == gen; t += Time.deltaTime)
                {
                    body.sprite = kangFrames[24 + (int)(t / .048f)];
                    yield return null;
                }
                if (body != null && pet.Gen == gen)
                {
                    StartCoroutine(KangRecover(caster, gen));
                    recovering = true;
                }
            }
            finally
            {
                if (!recovering && pet.Gen == gen) { ResetKangFlip(caster); pet.Playing = false; }
            }
        }

        IEnumerator KangRecover(BU caster, int gen)
        {
            var pet = caster.Pa;
            try
            {
                for (float t = 0; t < .56f && caster.Body != null && pet.Gen == gen; t += Time.deltaTime)
                {
                    caster.Body.sprite = kangFrames[Mathf.Min(39, 29 + (int)(t / .048f))];
                    yield return null;
                }
            }
            finally
            {
                if (pet.Gen == gen) { ResetKangFlip(caster); pet.Playing = false; }
            }
        }

        IEnumerator KangDive(Vector2 start, Vector2 end, float scale)
        {
            var wave = SoulSprite(kangFrames[58]);
            var head = SoulSprite(kangFrames[61]);
            head.sortingOrder = 30001;
            Vector2 d = end - start;
            float angle = Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg;
            wave.transform.localRotation = Quaternion.Euler(0, 0, angle);
            head.flipX = d.x < 0;
            head.transform.localScale = new Vector3(scale, scale, 1);
            for (float t = 0; t < .26f && wave != null && head != null; t += Time.deltaTime)
            {
                float p = t / .26f;
                float k = Mathf.SmoothStep(0, 1, p);
                wave.sprite = kangFrames[58 + Mathf.Min(2, (int)(p * 3))];
                wave.transform.localScale = new Vector3((.25f + .75f*k) * scale, (.31f + .69f*k) * scale, 1);
                wave.transform.localPosition = head.transform.localPosition = ToLocal(start + d * (p * (.32f + .68f*p)));
                yield return null;
            }
            if (wave != null) Destroy(wave.gameObject);
            if (head != null) Destroy(head.gameObject);
        }

        // Invoked only by the authoritative hit event, never miss/absorb.
        IEnumerator KangHit(BU caster, BU target, bool critical, float side)
        {
            Vector2 pos = KangPoint(target);
            var split = SoulSprite(kangFrames[40]);
            var tip = SoulSprite(kangFrames[60]);
            var head = SoulSprite(kangFrames[61]);
            Vector2 d = pos - caster.Pos - new Vector2(side * 102, -162) * caster.Pa.K;
            tip.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-d.y, d.x) * Mathf.Rad2Deg);
            head.flipX = split.flipX = d.x < 0;
            split.sortingOrder = 30002;
            head.sortingOrder = 30001;
            split.transform.localPosition = head.transform.localPosition = tip.transform.localPosition = ToLocal(pos);
            float k = caster.Pa.K;
            head.transform.localScale = tip.transform.localScale = split.transform.localScale = new Vector3(k, k, 1);
            yield return new WaitForSeconds(.08f);
            if (target.Body != null)
            {
                StartCoroutine(Knock(target, caster, critical ? 48 : 38));
                if (target.Pa != null) StartCoroutine(PetPlay(target, "hit", null));
                Shake(.045f, .15f);
            }
            for (float t = 0; t < .72f && split != null && head != null && tip != null; t += Time.deltaTime)
            {
                tip.color = head.color = new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, t / .23f));
                split.sprite = kangFrames[40 + Mathf.Min(17, (int)(t / .04f))];
                yield return null;
            }
            if (tip != null) Destroy(tip.gameObject);
            if (head != null) Destroy(head.gameObject);
            if (split != null) Destroy(split.gameObject);
        }
    }
}
