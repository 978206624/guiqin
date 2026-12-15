using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using GuiQin.Net;
using GuiQin.Quest;
using GuiQin.Pets;

namespace GuiQin.Inventory
{
    // 背包 / 装备 / 商店 / 锻造 / 宝石 的服务端逻辑（参考实现）。每个方法：校验 → 改状态 → 返回 (ok, msg)。
    // 真服务器在这里还要：数据库事务、物品流水（item_flow）、并发锁。规则对应网页版 game.js 的 ACTS.* / forgeDo / usePotion。
    public class InventoryService
    {
        readonly RoleState role; readonly Random rng = new Random();
        BagState Bag { get { return role.bag; } }
        static JToken D { get { return GameData.Raw; } }
        static JToken Item(string id) { return id == null ? null : D["items"][id]; }
        static string Name(string id) { var it = Item(id); return it != null ? (string)it["name"] : id; }
        static string Type(JToken it) { return (string)it["type"]; }

        public string Msg; public int Star = -1;

        public InventoryService(RoleState role) { this.role = role; }

        public static int InitialCapacity => (int)D["bagSize"];
        public static int MaxCapacity => (int)D["bagExpand"]["max"];
        public static int ExpansionStep => (int)D["bagExpand"]["step"];
        public static int ExpansionPrice => (int)D["bagExpand"]["yuanbao"];

        // 旧存档补足基础格子，保留玩家已解锁的容量。
        public static void EnsureBaseCapacity(BagState bag) => bag.cap = Math.Max(bag.cap, InitialCapacity);

        // 新角色的初始背包（data.start）
        public static BagState NewBag()
        {
            var st = D["start"]; var b = new BagState();
            foreach (var p in ((JObject)st["items"]).Properties()) b.items[p.Name] = (int)p.Value;
            foreach (var p in ((JObject)st["equip"]).Properties()) b.equip[p.Name] = (string)p.Value;
            b.cap = InitialCapacity;
            return b;
        }

        bool Fail(string m) { Msg = m; return false; }
        bool Ok(string m) { Msg = m; return true; }
        int Count(string id) { int n; return Bag.items.TryGetValue(id, out n) ? n : 0; }
        void AddItem(string id, int n) { int c = Count(id) + n; if (c <= 0) Bag.items.Remove(id); else Bag.items[id] = c; }
        bool CanHold(string id) { return Bag.items.ContainsKey(id) || Bag.items.Count < Bag.cap; }
        GearState Gear(string slot) { GearState g; if (!Bag.gear.TryGetValue(slot, out g)) Bag.gear[slot] = g = new GearState(); return g; }
        StatBlock Stats() { return RoleStats.Compute(role.cls, role.lv, Bag); }
        int Hp { get { return role.hp < 0 ? Stats().maxHp : role.hp; } }
        int Mp { get { return role.mp < 0 ? Stats().maxMp : role.mp; } }
        static int SocketCount(int star) { return ((JArray)D["forge"]["sockets"]).Count(n => star >= (int)n); }

        // 战斗里 / 背包里用药：返回 [气血, 法力] 的恢复量
        public bool Use(string id)
        {
            var it = Item(id); if (it == null || Count(id) <= 0) return Fail("没有这个物品");
            if (Type(it) != "potion") return Fail("这个物品不能直接使用");
            var st = Stats(); int hp = it["hp"] != null ? (int)it["hp"] : 0, mp = it["mp"] != null ? (int)it["mp"] : 0;
            if ((hp > 0 && Hp >= st.maxHp && mp == 0) || (mp > 0 && Mp >= st.maxMp && hp == 0)) return Fail(hp > 0 ? "气血已满" : "法力已满");
            AddItem(id, -1);
            role.hp = Math.Min(st.maxHp, Hp + hp); role.mp = Math.Min(st.maxMp, Mp + mp);
            return Ok("使用" + Name(id) + (hp > 0 ? "，气血 +" + hp : "") + (mp > 0 ? "，法力 +" + mp : ""));
        }

        // 战斗中使用：成功返回 (hp, mp) 恢复量，不检查“已满”
        public bool UseInBattle(string id, out int hp, out int mp)
        {
            hp = mp = 0; var it = Item(id);
            if (it == null || Type(it) != "potion" || Count(id) <= 0) return false;
            hp = it["hp"] != null ? (int)it["hp"] : 0; mp = it["mp"] != null ? (int)it["mp"] : 0;
            AddItem(id, -1); return true;
        }
        public int ItemCount(string id) { return Count(id); }
        public bool Take(string id, int n) { if (n <= 0 || Count(id) < n) return false; AddItem(id, -n); return true; }

        // 快捷回气丹优先补出战宠物，人物分配余量。直接服药和药囊储备各自沿用原规则。
        public bool QuickMana()
        {
            const string id = "mp_potion";
            if (Count(id) <= 0) return Fail("没有回气丹了，找货郎买点吧");
            int amount = (int)Item(id)["mp"];
            string pet = PetService.ActiveId(role);
            int current = PetService.CurrentMana(role, pet);
            int petAdd = pet == null ? 0 : Math.Min(amount, PetService.MaxMana(role.lv) - current);
            int playerAdd = Math.Min(amount - petAdd, Math.Max(0, Stats().maxMp - Mp));
            if (petAdd == 0 && playerAdd == 0) return Fail("人物和宠物法力已满");

            AddItem(id, -1);
            if (petAdd > 0) PetService.SaveMana(role, pet, current + petAdd);
            if (playerAdd > 0) role.mp += playerAdd;
            return Ok("使用回气丹" + (petAdd > 0 ? "，宠物法力 +" + petAdd : "") + (playerAdd > 0 ? "，人物法力 +" + playerAdd : ""));
        }

        public static int PouchCapacity(string id) => (int?)Item(id)?["pouchCapacity"] ?? 0;

        // 各款商城药囊限持一件，旧存档和首次获得的药囊从满储量开始。
        public static int PouchHealth(BagState bag, string id)
        {
            int capacity = PouchCapacity(id);
            return capacity > 0 && bag.pouchHealth.TryGetValue(id, out int left)
                ? Math.Max(0, Math.Min(left, capacity)) : capacity;
        }

        public static bool IsHealthPotion(string id)
        {
            var item = Item(id);
            return item != null && Type(item) == "potion" && (int?)item["hp"] > 0 && item["mp"] == null;
        }

        public bool StorePotion(string id)
        {
            if (id == "mp_potion") return StoreManaPotion(id);
            if (!IsHealthPotion(id) || Count(id) <= 0) return Fail("没有可存入的回血药");
            if (!HasPouch || PouchCapacity(Bag.equip["pouch"]) == 0) return Fail("请先装备可补充药量的药囊");
            return RefillPouch(id, (int)Item(id)["hp"]);
        }

        bool RefillPouch(string id, int amount)
        {
            string pouch = Bag.equip["pouch"];
            int left = PouchHealth(Bag, pouch);
            if (PouchCapacity(pouch) - left < amount) return Fail("药囊剩余空间不足，未消耗药品");
            AddItem(id, -1);
            Bag.pouchHealth[pouch] = left + amount;
            return Ok("存入" + Name(id) + "，药囊余量 +" + amount);
        }

        public bool StoreManaPotion(string id)
        {
            if (id != "mp_potion" || Count(id) <= 0) return Fail("没有可存入的回气丹");
            if (!HasPouch) return Fail("请先装备药囊");
            int amount = (int)Item(id)["mp"];
            if (PouchCapacity(Bag.equip["pouch"]) > 0) return RefillPouch(id, amount);
            if (Bag.manaReserve > int.MaxValue - amount) return Fail("法力储备已满");
            AddItem(id, -1);
            Bag.manaReserve += amount;
            string restored = RestorePouchMana();
            return Ok("存入回气丹，法力储备 " + Bag.manaReserve + (restored == null ? "" : "　" + restored));
        }

        bool HasPouch => Bag.equip.TryGetValue("pouch", out string id) && !string.IsNullOrEmpty(id);

        // 已穿戴商城药囊的旧档补一次装备效果。后续重登、断线重连不重复扣药量。
        public bool ApplyEquippedPouchOnLoad()
        {
            if (Bag.pouchAutoApplied || !HasPouch || PouchCapacity(Bag.equip["pouch"]) == 0) return false;
            RestorePouch();
            return true;
        }

        public string RestorePouch()
        {
            if (!HasPouch) return null;
            string id = Bag.equip["pouch"];
            if (PouchCapacity(id) > 0)
            {
                Bag.pouchAutoApplied = true;
                Bag.pouchHealth[id] = PouchHealth(Bag, id);
            }
            int heal = PouchHeal();
            string mana = RestorePouchMana();
            if (heal == 0) return mana;
            return "药囊回血 +" + heal + (mana == null ? "" : "　" + mana);
        }

        public string RestorePouchMana()
        {
            if (!HasPouch) return null;
            string id = Bag.equip["pouch"];
            int stock = PouchHealth(Bag, id);
            if (Bag.manaReserve <= 0 && stock == 0) return null;

            // 优先用完旧档已存的法力储备。商城药囊可直接用剩余通用药量补蓝。
            int TakeMana(int missing)
            {
                if (missing <= 0) return 0;
                int saved = Math.Min(Math.Max(0, Bag.manaReserve), missing);
                Bag.manaReserve -= saved;
                int used = Math.Min(stock, missing - saved);
                stock -= used;
                if (used > 0) Bag.pouchHealth[id] = stock;
                return saved + used;
            }

            int playerAdd = TakeMana(Stats().maxMp - Mp);
            if (playerAdd > 0) role.mp += playerAdd;
            string pet = PetService.ActiveId(role);
            int current = PetService.CurrentMana(role, pet);
            int petAdd = pet == null ? 0 : TakeMana(PetService.MaxMana(role.lv) - current);
            if (petAdd > 0) PetService.SaveMana(role, pet, current + petAdd);

            if (playerAdd == 0 && petAdd == 0) return null;
            var parts = new List<string>();
            if (playerAdd > 0) parts.Add("人物 +" + playerAdd);
            if (petAdd > 0) parts.Add("宠物 +" + petAdd);
            return "药囊补蓝：" + string.Join("、", parts);
        }

        // 商城药囊按实际缺口扣药量，原有药囊仍按部位气血加成回血。
        public int PouchHeal()
        {
            if (!HasPouch || role.hp < 0) return 0;
            string id = Bag.equip["pouch"];
            bool stored = PouchCapacity(id) > 0;
            int available = stored ? PouchHealth(Bag, id) :
                RoleStats.SlotBonus(Bag, "pouch").TryGetValue("hp", out float bonus) ? (int)bonus : 0;
            int add = Math.Min(available, Stats().maxHp - role.hp);
            if (add <= 0) return 0;
            if (stored) Bag.pouchHealth[id] = available - add;
            role.hp += add;
            return add;
        }

        // 和 Give 一样，同一物品可叠加；只计算新增的种类。此检查不修改背包。
        public int MissingSlots(Dictionary<string, int> items)
        {
            int needed = 0;
            foreach (var kv in items)
                if (kv.Value > 0 && !Bag.items.ContainsKey(kv.Key)) needed++;
            return Math.Max(0, needed - Math.Max(0, Bag.cap - Bag.items.Count));
        }

        // 单种物品整批入包；容量不足时返回 false。
        public bool Give(string id, int n)
        {
            if (Item(id) == null || n <= 0) return false;
            if (!CanHold(id)) return false;
            AddItem(id, n); return true;
        }

        // 战斗中带进去的药品清单（开战时快照，供指令面板显示）
        public Dictionary<string, int> Potions()
        {
            var o = new Dictionary<string, int>();
            foreach (var kv in Bag.items) { var it = Item(kv.Key); if (it != null && Type(it) == "potion") o[kv.Key] = kv.Value; }
            return o;
        }

        public bool Equip(string id)
        {
            var it = Item(id); if (it == null || Type(it) != "equip" || it["slot"] == null) return Fail("这个不能装备");
            if (Count(id) <= 0) return Fail("背包里没有这件装备");
            string slot = (string)it["slot"], old; Bag.equip.TryGetValue(slot, out old);
            AddItem(id, -1); if (!string.IsNullOrEmpty(old)) AddItem(old, 1);
            Bag.equip[slot] = id;
            role.hp = Math.Min(Hp, Stats().maxHp);
            string restored = slot == "pouch" && PouchCapacity(id) > 0 ? RestorePouch() : null;
            return Ok("装备了" + Name(id) + (restored == null ? "" : "　" + restored));
        }

        public bool Unequip(string slot)
        {
            string id; if (!Bag.equip.TryGetValue(slot, out id) || string.IsNullOrEmpty(id)) return Fail("这个部位是空的");
            if (!CanHold(id)) return Fail("背包已满");
            Bag.equip.Remove(slot); AddItem(id, 1);
            role.hp = Math.Min(Hp, Stats().maxHp);
            return Ok("卸下了" + Name(id));
        }

        public bool DailyGift(DateTime utcNow)
        {
            string today = utcNow.AddHours(8).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            if (role.giftDay == today) return Fail("今日福利已领取");
            Rewards.Grant(role, 0, 200, new Dictionary<string, int> { { "hp_potion", 2 } }, out var lost);
            role.giftDay = today;
            return Ok("领取福利：银两 +200，金创药 ×2" + (lost.Count > 0 ? "（背包满了，药品丢失）" : ""));
        }

        public bool Expand(int expectedCapacity)
        {
            if (Bag.cap >= MaxCapacity) return Fail("背包已达容量上限");
            if (expectedCapacity != Bag.cap) return Fail("背包容量已变化，请重新确认");
            int price = ExpansionPrice;
            if (role.yuanbao < price) return Fail("元宝不足");

            role.yuanbao -= price;
            Bag.cap = Math.Min(MaxCapacity, Bag.cap + ExpansionStep);
            return Ok("背包已扩容至 " + Bag.cap + " 格");
        }

        // 购买只接受货号和件数，币种、价格与物品由共享目录确定。
        public bool BuyMall(string offerId, int quantity, out MallPurchase purchase)
        {
            purchase = null;
            if (quantity < 1 || quantity > 9999) return Fail("购买数量必须为 1 到 9999");
            var offer = GameData.MallOffers.FirstOrDefault(x => x.id == offerId);
            if (offer == null) return Fail("商品不存在或已下架");

            int count = Count(offer.item);
            if (offer.kind == "装备")
            {
                if (quantity != 1) return Fail("装备类商品单次只能购买 1 件");
                if (count > 0 || Bag.equip.ContainsValue(offer.item)) return Fail("已持有该装备");
            }
            int balance = offer.Balance(role);
            long total = (long)offer.price * quantity;
            if (total > balance) return Fail(MallOffer.CurrencyName(offer.currency) + "不足");
            if (quantity > int.MaxValue - count) return Fail("物品数量已达上限");
            if (!Give(offer.item, quantity)) return Fail("背包已满");

            int remaining = balance - (int)total;
            switch (offer.currency)
            {
                case "coin": role.coin = remaining; break;
                case "yuanbao": role.yuanbao = remaining; break;
                case "silverNote": role.silverNote = remaining; break;
            }
            purchase = new MallPurchase
            {
                Offer = offer, BalanceBefore = balance, BalanceAfter = remaining,
                CountBefore = count, CountAfter = count + quantity
            };
            return Ok("已购买 " + offer.name + " ×" + quantity);
        }

        public bool Sell(string id)
        {
            var it = Item(id); if (it == null || Count(id) <= 0) return Fail("没有这个物品");
            int price = it["price"] != null ? (int)it["price"] : 0;
            if (price <= 0) return Fail("任务物品不能出售");
            if (Type(it) == "potion") return Fail("药品不能出售");
            AddItem(id, -1); role.coin += price;
            return Ok("卖出" + Name(id) + "，银两 +" + price);
        }

        public bool Sort()
        {
            var order = new Dictionary<string, int> { { "equip", 0 }, { "gem", 1 }, { "potion", 2 }, { "mat", 3 } };
            Func<string, int> q = i => Item(i)["q"] != null ? (int)Item(i)["q"] : 1;
            var ids = Bag.items.Keys.Where(i => Item(i) != null).OrderBy(i => order[Type(Item(i))]).ThenByDescending(q).ToList();
            var o = new Dictionary<string, int>(); foreach (var i in ids) o[i] = Bag.items[i];
            Bag.items = o; return Ok("已整理背包");
        }

        // ---------- 商店 ----------
        public bool Buy(string shop, string id)
        {
            var sh = D["shops"][shop]; if (sh == null || !sh["sell"].Any(x => (string)x == id)) return Fail("这家店不卖这个");
            int price = (int)Item(id)["price"];
            if (role.coin < price) return Fail("银两不够");
            if (!CanHold(id)) return Fail("背包已满");
            role.coin -= price; AddItem(id, 1); return Ok("买下了" + Name(id));
        }

        public bool ShopSell(string shop, string id)
        {
            if (D["shops"][shop] == null) return Fail("没有这家店");
            var it = Item(id); if (it == null || Count(id) <= 0) return Fail("没有这个物品");
            if (Type(it) != "mat" || !(it["price"] != null && (int)it["price"] > 0)) return Fail("这里只收材料");
            AddItem(id, -1); role.coin += (int)it["price"]; return Ok("卖出" + Name(id));
        }

        // ---------- 锻造 / 宝石 ----------
        // 锻造报价（客户端只用来显示，真正的成功率服务端自己算）
        public static void ForgeQuote(string itemId, int star, string gemId, out int coin, out float rate)
        {
            var F = D["forge"]; var it = Item(itemId); var gi = Item(gemId);
            float mul = (float)F["qMul"][(it != null && it["q"] != null ? (int)it["q"] : 1).ToString()];
            coin = star >= (int)F["max"] ? 0 : (int)Math.Round((float)F["coin"][star] * mul, MidpointRounding.AwayFromZero);
            int fl = gi != null && gi["forge"] != null ? (int)gi["forge"] : 0;
            rate = star >= (int)F["max"] || fl == 0 ? 0f : fl >= 5 ? 1f : Math.Min(1f, (float)F["rate"][star] + (float)F["gemBonus"][fl - 1]);
        }

        public bool Forge(string slot, string gemId)
        {
            var F = D["forge"]; string id; if (!Bag.equip.TryGetValue(slot, out id) || id == null) return Fail("这个部位没有装备");
            var it = Item(id); var gr = Gear(slot); int s0 = gr.star;
            if (s0 >= (int)F["max"]) return Fail("已经满星");
            var gi = Item(gemId); if (gi == null || gi["forge"] == null) return Fail("先选一颗锻造宝石");
            float mul = (float)F["qMul"][(it["q"] != null ? (int)it["q"] : 1).ToString()];
            int coin = (int)Math.Round((float)F["coin"][s0] * mul, MidpointRounding.AwayFromZero);
            if (role.coin < coin) return Fail("银两不够");
            if (Count(gemId) <= 0) return Fail("没有" + Name(gemId) + "了");
            role.coin -= coin; AddItem(gemId, -1);
            int fl = (int)gi["forge"]; float rate = fl >= 5 ? 1f : Math.Min(1f, (float)F["rate"][s0] + (float)F["gemBonus"][fl - 1]);
            if (rng.NextDouble() < rate) { gr.star++; Star = gr.star; return Ok("锻造成功！" + Name(id) + " " + gr.star + " 星"); }
            if (s0 >= (int)F["dropFrom"]) { gr.star--; Star = gr.star; return Ok("锻造失败……" + Name(id) + " 掉到了 " + gr.star + " 星"); }
            Star = gr.star; return Ok("锻造失败，星级没有变化");
        }

        public bool Inlay(string slot, int i, string gemId)
        {
            if (!Bag.equip.ContainsKey(slot)) return Fail("这个部位没有装备");
            var gr = Gear(slot);
            if (i < 0 || i >= SocketCount(gr.star)) return Fail("这个孔还没解锁");
            var g = Item(gemId); if (g == null || Type(g) != "gem" || Count(gemId) <= 0) return Fail("没有这颗宝石");
            while (gr.gems.Count <= i) gr.gems.Add(null);
            if (gr.gems[i] != null) return Fail("这个孔已经镶了宝石");
            gr.gems[i] = gemId; AddItem(gemId, -1);
            role.hp = Math.Min(Hp, Stats().maxHp);
            return Ok("镶嵌了" + Name(gemId));
        }

        public bool Uninlay(string slot, int i)
        {
            var gr = Gear(slot); string gid = i >= 0 && i < gr.gems.Count ? gr.gems[i] : null;
            if (gid == null) return Fail("这个孔是空的");
            if (!CanHold(gid)) return Fail("背包已满");
            gr.gems[i] = null; AddItem(gid, 1);
            role.hp = Math.Min(Hp, Stats().maxHp);
            return Ok("摘下了" + Name(gid));
        }

        public bool Merge(string id)
        {
            var it = Item(id); if (it == null || Type(it) != "gem" || (int)it["lv"] >= 5) return Fail("这个不能合成");
            if (Count(id) < 3) return Fail("需要三颗");
            string next = System.Text.RegularExpressions.Regex.Replace(id, "_\\d$", "_" + ((int)it["lv"] + 1));
            if (Item(next) == null) return Fail("没有更高阶的宝石");
            if (!CanHold(next) && Count(id) > 3) return Fail("背包已满");
            AddItem(id, -3); AddItem(next, 1); return Ok("合成了" + Name(next));
        }
    }
}
