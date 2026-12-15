using System;
using System.Collections.Generic;
using GuiQin.Quest;
using UnityEngine;
using UnityEngine.UI;

namespace GuiQin
{
    public partial class ModalUi
    {
        GameObject questPanel;

        void ClearQuest()
        {
            if (questPanel == null) return;
            questPanel.SetActive(false);
            UnityEngine.Object.Destroy(questPanel);
            questPanel = null;
            box.gameObject.SetActive(true);
        }

        // 复用弹窗遮罩和输入拦截，任务长文、奖励可滚动，底部操作区始终可见。
        public void OpenQuest(Beat quest, int step, int count, Action go, bool foxPending = false)
        {
            ClearQuest();
            box.gameObject.SetActive(false);
            root.SetActive(true);
            const int width = 640, pad = 36, inner = width - pad * 2;
            var gold = WebUi.C("#f2d48b");
            var muted = WebUi.C("#b6abbc");
            var panel = Ui.Box("questDetails", root.transform, Color.white);
            questPanel = panel.gameObject;
            WebUi.Dress(panel, WebUi.C("#211b2c"), WebUi.C("#211b2c"), WebUi.C("#917154"), 14);
            var viewport = Ui.Box("viewport", panel.transform, Color.clear);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport.rectTransform;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 32;
            var content = Ui.Rect("content", viewport.transform);
            content.pivot = Vector2.up;
            scroll.content = content;

            var header = Ui.Rect("header", panel.transform);
            RectTransform section = header;
            float y = 0;
            float Label(string id, string value, int fontSize, Color color, float x, float w,
                float minHeight, bool bold = false, bool center = false, float spacing = 1f)
            {
                var t = Ui.Label(id, section, value, fontSize, color, center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft);
                // 量出折行高度后只向下扩展，避免长文首行上移、末尾留白。
                t.rectTransform.pivot = Vector2.up;
                t.supportRichText = false;
                t.lineSpacing = spacing;
                if (bold) t.fontStyle = FontStyle.Bold;
                WebUi.At(t.rectTransform, x, y, w, minHeight);
                float h = Mathf.Max(minHeight, Mathf.Ceil(t.preferredHeight));
                t.rectTransform.sizeDelta = new Vector2(w, h);
                return h;
            }

            void Divider()
            {
                var line = Ui.Box("divider", section, WebUi.C("#665866"));
                line.raycastTarget = false;
                WebUi.At(line.rectTransform, 0, y, inner, 1);
                y += 16;
            }

            void Field(string name, string value, Color color, bool bold = false)
            {
                if (string.IsNullOrEmpty(value)) return;
                Label("label", name, 22, muted, 0, 120, 40);
                y += Label("value", value, 24, color, 128, inner - 128, 40, bold);
            }

            y += Label("title", quest?.title ?? "任务详情", 36, gold, 0, inner - 50, 48, true);
            if (!string.IsNullOrEmpty(quest?.chapter))
                y += Label("chapter", quest.chapter, 22, muted, 0, inner, 34);
            y += 12;
            Divider();
            float top = 24 + y;
            WebUi.At(header, pad, 24, inner, y);
            section = content;
            y = 0;
            string summary = quest == null ? StoryBeats.EndMessage : quest.summary;
            if (!string.IsNullOrEmpty(summary))
                y += Label("summary", summary, 23, WebUi.Text, 0, inner, 36, spacing: 1.22f) + 16;
            if (quest != null)
            {
                Field("当前目标", quest.goal, gold, true);
                if (quest.type == "kill") Field("任务进度", Mathf.Clamp(count, 0, quest.n) + " / " + quest.n, WebUi.Text);
                if (quest.map != null && GameData.Maps.TryGetValue(quest.map, out var map))
                    Field("任务地点", map.name, WebUi.C("#9dd4ad"));
            }

            var rewards = QuestRewards(quest, step);
            if (foxPending && quest?.qid == "1000") rewards.Add(("b_fox", "玄晶天狐"));
            if (rewards.Count > 0)
            {
                y += 20;
                Divider();
                y += Label("rewardTitle", "完成奖励", 24, WebUi.Text, 0, inner, 34) + 8;
                int columns = Math.Min(4, rewards.Count);
                float cell = (float)inner / columns;
                for (int i = 0; i < rewards.Count; i += columns)
                {
                    int end = Math.Min(i + columns, rewards.Count);
                    for (int j = i; j < end; j++)
                    {
                        var icon = WebUi.Icon("icon", content, rewards[j].icon);
                        WebUi.At(icon.rectTransform, (j - i + 0.5f) * cell - 41, y, 82, 82);
                    }
                    y += 86;
                    float rowHeight = 0;
                    for (int j = i; j < end; j++)
                        rowHeight = Mathf.Max(rowHeight, Label("reward", rewards[j].text, 20, WebUi.Text,
                            (j - i) * cell + 2, cell - 4, 30, center: true));
                    y += rowHeight + 10;
                }
            }

            float visible = Mathf.Min(y, 860 - top);
            WebUi.At(content, 0, 0, inner, y);
            WebUi.At(viewport.rectTransform, pad, top, inner, visible);
            scroll.vertical = y > visible;
            float bottom = top + visible + 36;
            panel.rectTransform.sizeDelta = new Vector2(width, bottom + 64 + pad);
            var close = Ui.Btn("close", panel.transform, "×", 34, Color.clear, Close);
            WebUi.At(close.image.rectTransform, width - 74, 12, 60, 60);
            close.GetComponentInChildren<Text>().color = muted;

            void ActionButton(string id, string text, string bg, float x, float w, Action action)
            {
                var b = Ui.Btn(id, panel.transform, text, 27, Color.clear, () => { Close(); action?.Invoke(); });
                if (action != null) b.GetComponentInChildren<Text>().fontStyle = FontStyle.Bold;
                var color = WebUi.C(bg);
                WebUi.Dress(b.image, color, color, Color.clear, 10);
                WebUi.At(b.image.rectTransform, x, bottom, w, 64);
            }
            ActionButton("back", "返回", "#483e57", pad, quest == null ? inner : 210, null);
            if (quest != null) ActionButton("go", "前往目标", "#9d3834", pad + 226, inner - 226, go);
        }

        static List<(string icon, string text)> QuestRewards(Beat quest, int step)
        {
            var rewards = new List<(string icon, string text)>();
            if (quest == null) return rewards;
            // 完成奖励只存在同一任务的末步，入门节点没有 qid。
            while (!quest.last && quest.qid != null)
            {
                var next = StoryBeats.At(++step);
                if (next == null || next.qid != quest.qid) break;
                quest = next;
            }
            if (quest.exp > 0) rewards.Add(("quest_exp", "经验 +" + quest.exp));
            if (quest.coin > 0) rewards.Add(("quest_coins", "银两 +" + quest.coin));
            foreach (var item in quest.items)
            {
                if (item.Value <= 0) continue;
                var data = GameData.Raw["items"][item.Key];
                string icon = (string)data?["icon"] ?? item.Key;
                string key = Art.Has("quest_" + icon) ? "quest_" + icon : "item_" + icon;
                rewards.Add((Art.Has(key) ? key : "icon_quest", ((string)data?["name"] ?? item.Key) + " ×" + item.Value));
            }
            return rewards;
        }
    }
}
