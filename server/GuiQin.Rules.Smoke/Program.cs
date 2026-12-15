using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using GuiQin.Battle;
using GuiQin.Inventory;
using GuiQin.Net;
using GuiQin.Quest;
using GuiQin.Pets;
using GuiQin.Sect;
using GuiQin;

internal static class Program
{
    const int Seed = 12346;

    static int Main(string[] args)
    {
        bool printOnly = args.Length == 1 && args[0] == "--print";
        if (args.Length > 0 && !printOnly)
        {
            Console.Error.WriteLine("用法：GuiQin.Rules.Smoke [--print]");
            return 1;
        }

        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Console.OutputEncoding = new UTF8Encoding(false);
        GameData.Load(new FileDataSource(Path.Combine(AppContext.BaseDirectory, "Data")));

        string actual = RunBattle();
        if (!string.Equals(actual, RunBattle(), StringComparison.Ordinal))
        {
            Console.Error.WriteLine("同一种子两次战斗的输出不一致。");
            return 1;
        }

        Console.Write(actual);
        if (printOnly) return 0;

        string snapshot = Path.Combine(AppContext.BaseDirectory, "Snapshots", "battle-seed-12346.txt");
        if (!File.Exists(snapshot) || !string.Equals(actual, File.ReadAllText(snapshot).Replace("\r\n", "\n"), StringComparison.Ordinal))
        {
            Console.Error.WriteLine("战斗输出与快照不一致：" + snapshot);
            return 1;
        }
        VerifyStoryFox();
        VerifySectStory();
        VerifyQuestRoutes();
        VerifyRewardCapacity();
        VerifyPetSurvivesOwner();
        Console.WriteLine("宠物续战：主角倒下后继续行动，宠物独力可获胜，全员倒下才判负。");
        VerifyPetManaAndPouch();
        VerifyMallPouches();
        VerifyQuickMana();
        VerifyAutoPlayerSkills();
        VerifyAutoPetSkills();
        VerifyFoxfireTargets();
        VerifySoulStrike();
        Console.WriteLine("宠物法力：旧档从零开始，药囊补蓝，施法扣蓝，换宠和下一场保留各自法力。");
        return 0;
    }

    static void VerifyRewardCapacity()
    {
        var role = new RoleState { id = "capacity", foxPending = true, cls = "novice_f", lv = 20, bag = InventoryService.NewBag() };
        var quest = new QuestService(role);
        var inv = new InventoryService(role);
        // 使用真实物品填充到基础容量，不改生产数据或格数。
        role.bag.items.Clear();
        inv.Give("hp_potion", 1);
        foreach (var item in GameData.Raw["items"].Children<Newtonsoft.Json.Linq.JProperty>())
        {
            if (role.bag.items.Count == role.bag.cap) break;
            if (item.Name != "cloth_armor" && item.Name != "peace_charm" && item.Name != "leather_armor" &&
                item.Name != "ore" && item.Name != "hp_potion") inv.Give(item.Name, 1);
        }
        if (role.bag.items.Count != role.bag.cap) throw new InvalidOperationException("未构造满背包。");
        var first = quest.Current;
        int coins = role.coin;
        var denied = quest.Talk(first.npc);
        if (!role.foxPending || denied.ok || denied.msg == null || role.step != 0 || role.coin != coins || role.exp != 0 ||
            inv.ItemCount("hp_potion") != 1 || denied.items.Count != 0)
            throw new InvalidOperationException("满包交任务不得部分发奖或推进。");
        void FreeOne() => inv.Take(role.bag.items.Keys.First(id => id != "hp_potion" && id != "cloth_armor"), 1);
        FreeOne();
        var paid = quest.Talk(first.npc);
        if (!paid.done || role.step != 1 || inv.ItemCount("hp_potion") != 3 || inv.ItemCount("cloth_armor") != 1 ||
            quest.Talk(first.npc).ok || role.coin != coins + first.coin || role.exp != first.exp)
            throw new InvalidOperationException("腾一格后应叠加药品、发放护甲并且仅结算一次。");

        while (quest.Current.qid != "1002" || !quest.Current.last) role.step++;
        var stage = GameData.Stages["s_xinmo"];
        if (quest.CheckStage(stage) == null || quest.CheckStage(GameData.Stages["dummy"]) != null)
            throw new InvalidOperationException("满包仅应阻挡有物品奖励的收尾战。");
        FreeOne();
        if (quest.CheckStage(stage) != null) throw new InvalidOperationException("药品可叠加，仅需预留一格。");
        var battle = BattleFactory.Create(role, stage, Seed);
        // 末瓶药消耗会同时腾出一格；战利品和任务都含金创药，按实际入包数合并。
        while (inv.ItemCount("hp_potion") > 0)
            if (!inv.UseInBattle("hp_potion", out _, out _)) throw new InvalidOperationException("无法消耗药品。");
        while (battle.Engine.Over == null && battle.Engine.Round < 100)
            battle.Engine.RunRound(new BattleCmd { type = "skill", skill = "attack", target = 1 });
        var end = BattleSettlement.Settle(role, battle);
        if (!end.questDone || end.items["peace_charm"] != 1 || end.items["hp_potion"] != 3 ||
            inv.ItemCount("peace_charm") != 1 || inv.ItemCount("hp_potion") != 3 ||
            quest.OnWin(stage, out _, out _) != null || quest.CheckStage(stage) == null)
            throw new InvalidOperationException("战利品与任务合并不正确或可重复领奖。");
        role.sect = "dao";
        while (quest.Current.qid != "1008") role.step++;
        var worms = GameData.Stages["s_worm"];
        if (quest.CheckStage(worms) != null) throw new InvalidOperationException("未达标清怪不应受限。");
        role.cnt = quest.Current.n - worms.enemies.Count;
        if (quest.CheckStage(worms) == null) throw new InvalidOperationException("清怪收尾战必须检查容量。");
        // 韩信必掉金创药，任务发两块矿。只余一格时应留矿，不能让掉落抢占任务格。
        while (quest.Current.qid != "1012") role.step++;
        role.cnt = 0;
        inv.Take("hp_potion", 3);
        var boss = GameData.Stages["s_hanxin"];
        if (quest.CheckStage(boss) != null) throw new InvalidOperationException("任务奖励还有一格可用。");
        var duel = BattleFactory.Create(role, boss, Seed);
        while (duel.Engine.Over == null && duel.Engine.Round < 100)
            duel.Engine.RunRound(new BattleCmd { type = "skill", skill = "attack", target = 1 });
        var final = BattleSettlement.Settle(role, duel);
        if (!final.questDone || final.items.Count != 1 || final.items["ore"] != 2 || inv.ItemCount("ore") != 2 ||
            inv.ItemCount("hp_potion") != 0 || string.IsNullOrEmpty(final.note))
            throw new InvalidOperationException("满包应优先任务奖励，并准确报告随机掉落未入包。");
        Console.WriteLine("满包奖励：对话重试、只发一次、叠加、战中用药、胜利合并、清怪末战通过。");
    }

    static void VerifyQuestRoutes()
    {
        var beats = new List<Beat>();
        while (StoryBeats.At(beats.Count) is Beat next) beats.Add(next);
        var talk = beats.First(b => b.type == "talk");
        var spot = beats.First(b => b.qid == "1003" && b.type == "spot");
        var fight = beats.First(b => b.qid == "1007" && b.type == "fight");
        var kill = beats.First(b => b.qid == "1008" && b.type == "kill");
        var gate = StoryBeats.Current(new RoleState { step = beats.IndexOf(fight) });
        if (!gate.IsSectGate || !QuestRoute.Direct(gate) || !QuestRoute.Direct(talk) ||
            QuestRoute.NextPortal(talk, "town") != null || QuestRoute.NextPortal(gate, "creek") != null)
            throw new InvalidOperationException("对话和入门不应引导至普通传送阵。");
        foreach (var origin in new[] { "taixuforest", "taixupeak" })
            if (QuestRoute.NextPortal(fight, origin) != "town" || QuestRoute.NextPortal(fight, "town") != "wild")
                throw new InvalidOperationException("入门后应经汉中郡前往城外·竹林。");
        if (QuestRoute.NextPortal(spot, "outskirts") != "creek" ||
            QuestRoute.NextPortal(kill, "pine") != "wild" ||
            QuestRoute.NextPortal(kill, kill.map) != null ||
            QuestRoute.NextPortal(fight, "tower1") != null ||
            QuestRoute.NextPortal(new Beat { type = "spot", map = "taixupeak" }, "town") != null)
            throw new InvalidOperationException("采集或战斗路线有误，同图和无路时不得误走其他传送阵。");
        var finished = new RoleState { step = beats.Count, sect = "dao" };
        if (StoryBeats.Current(finished) != null || !StoryBeats.EndMessage.Contains(beats.Last().chapter))
            throw new InvalidOperationException("主线结束提示应引用最后一章。");
        Console.WriteLine("主线导航：对话、两派入门、采集、战斗、击杀、无路和末章提示通过。");
    }

    static void VerifyStoryFox()
    {
        RoleState Fresh() => new RoleState { foxPending = true, cls = "novice_f", lv = 1, bag = InventoryService.NewBag() };
        RoleState Reload(RoleState r) => Newtonsoft.Json.JsonConvert.DeserializeObject<RoleState>(Newtonsoft.Json.JsonConvert.SerializeObject(r));
        var role = Reload(Fresh());
        var battle = BattleFactory.Create(role, GameData.Stages["boar"], Seed);
        if (battle.Engine.Pet != null || battle.View.petSkills.Count != 0 || new PetService(role).Run(PetCmd.Use, "fox").ok)
            throw new InvalidOperationException("建角后不能提前出战天狐。");
        battle.Engine.RunRound(new BattleCmd { type = "auto" });
        new InventoryService(role).ApplyEquippedPouchOnLoad();
        var quest = new QuestService(role);
        if (quest.Talk("wrong").ok || !role.foxPending || !quest.Talk("elder").foxJoined)
            throw new InvalidOperationException("首次村长交付应招募天狐。");
        role = Reload(role);
        if (new QuestService(role).Talk("elder").foxJoined || role.petOwn.Count(x => x == "fox") != 1 ||
            BattleFactory.Create(role, GameData.Stages["boar"], Seed).PetId != "fox")
            throw new InvalidOperationException("重进或重复交付后的出战错误。");
        var alt = Fresh();
        new PetService(alt).Run(PetCmd.Gift, null);
        if (alt.petAct != "ss_1227" || !new QuestService(alt).Talk("elder").foxJoined || alt.petAct != "ss_1227")
            throw new InvalidOperationException("不能覆盖已有出战。");
        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<RoleState>("{}");
        if (PetService.ActiveId(old) != "fox") throw new InvalidOperationException("旧存档应保留天狐。");
        Console.WriteLine("天狐：无宠战斗、村长交付、重进防重、保留已有出战、旧档兼容通过。");
    }

    static void VerifySectStory()
    {
        foreach (var sect in new[] { "dao", "mo" })
        {
            var role = new RoleState { cls = "novice_f", lv = 1, bag = InventoryService.NewBag() };
            var quest = new QuestService(role);
            int earned = 0;
            while (!quest.Current.IsSectGate)
            {
                var beat = quest.Current;
                if (beat.IsTalk)
                {
                    var result = quest.Talk(beat.npc);
                    if (!result.ok || result.exp != beat.exp) throw new InvalidOperationException("主线对话未推进或重复补发了经验。");
                    earned += result.exp;
                }
                else
                {
                    var stage = GameData.Stages[beat.stage];
                    if (quest.CheckStage(stage) != null) throw new InvalidOperationException("第一章战斗被意外阻止。");
                    int exp = stage.enemies.Sum(id => (int)GameData.Raw["enemies"][id]["exp"]);
                    Rewards.Grant(role, exp, 0, null, out _);
                    quest.OnWin(stage, out _, out var result);
                    earned += exp + result.exp;
                }
            }
            var inventory = new InventoryService(role);
            if (role.lv != 10 || role.exp != 0 || earned != 5400 ||
                inventory.ItemCount("cloth_armor") != 1 || inventory.ItemCount("iron_sword") != 1 ||
                inventory.ItemCount("bronze_bell") != 1)
                throw new InvalidOperationException("第一章的自然升级或装备发奖不正确。");

            int step = role.step;
            var boss = GameData.Stages["s_mystery"];
            if (quest.CheckStage(boss) == null || quest.Talk("zc_elder").ok ||
                !new SectService(role).Join(sect).ok || role.step != step ||
                quest.Current.qid != "1007" || quest.CheckStage(boss) != null)
                throw new InvalidOperationException("入门应解除主线门槛并延续原进度。");

            var old = new RoleState { cls = "novice_f", lv = 4, exp = 123, coin = 55, step = step + 2, cnt = 3, bag = InventoryService.NewBag() };
            if (QuestService.EnsureSectLevel(old) <= 0 || old.lv != 10 || old.exp != 0 ||
                old.step != step + 2 || old.cnt != 3 || old.coin != 55 ||
                new InventoryService(old).ItemCount("cloth_armor") != 0 || QuestService.EnsureSectLevel(old) != 0)
                throw new InvalidOperationException("旧角色的经验补足不应重发奖励或改动进度。");
        }
        Console.WriteLine("主线入门：第一章升到 10 级并发放装备，两派均能解锁赵村，旧存档保留节拍。");
    }

    static void VerifyPetSurvivesOwner()
    {
        var skills = GameData.Raw["skills"].ToObject<Dictionary<string, SkillDef>>();
        var names = new Dictionary<string, string>();
        foreach (bool petWins in new[] { true, false })
        {
            var player = new BUnit { Id = 1, Side = "ally", Me = true, Hp = 1, MaxHp = 1, Spd = 40, Crit = 0 };
            var pet = new BUnit { Id = 2, Side = "ally", Row = "pet", Hp = 2000, MaxHp = 2000, Atk = 150, Spd = 20, Aggro = 0, Crit = 0 };
            var enemy = new BUnit { Id = 3, Side = "enemy", Hp = 350, MaxHp = 350, Atk = 200, Spd = 200, Crit = 0 };
            var engine = new BattleEngine(new List<BUnit> { player, pet, enemy }, skills, names, Seed);
            if (!engine.AcceptsPetCommand("bite") || engine.AcceptsPetCommand("pokong"))
                throw new InvalidOperationException("宠物技能白名单无效。");
            var first = engine.RunRound(new BattleCmd { type = "defend", petSkill = "bite", petTarget = enemy.Id });
            if (player.Alive || !pet.Alive || engine.Over != null || !first.Any(e => e.t == "act" && e.u == pet.Id))
                throw new InvalidOperationException("主角倒下时，宠物应在当前回合继续出手。");

            if (!petWins) pet.Hp = 1;
            var next = engine.RunRound(new BattleCmd { type = "flee", petSkill = "bite", petTarget = enemy.Id });
            if (next.Any(e => e.t == "flee"))
                throw new InvalidOperationException("倒下的主角不能提交逃跑指令。");
            if (petWins && !next.Any(e => e.t == "act" && e.u == pet.Id && e.skill == "bite"))
                throw new InvalidOperationException("主角倒下后，宠物应执行玩家选择的技能。");
            while (engine.Over == null && engine.Round < 20)
                engine.RunRound(new BattleCmd { type = "auto" });
            if (engine.Over != (petWins ? "win" : "lose") || player.Alive || pet.Alive != petWins)
                throw new InvalidOperationException("宠物独力战斗结果不正确。");
        }
    }

    static void VerifyPetManaAndPouch()
    {
        var role = new RoleState { cls = "novice_f", lv = 12, map = "village", bag = InventoryService.NewBag() };
        var inventory = new InventoryService(role);
        var stage = GameData.Stages["boar"];
        var empty = BattleFactory.Create(role, stage, Seed);
        if (empty.Engine.Pet.Mp != 0 || empty.Engine.Pet.MaxMp != 108 ||
            empty.View.petSkills.Single(s => s.id == "foxfire").mp != 20)
            throw new InvalidOperationException("旧存档的法力或宠物技能消耗不正确。");
        var unavailable = empty.Engine.RunRound(new BattleCmd { type = "defend", petSkill = "foxfire", petTarget = 1 });
        if (!unavailable.Any(e => e.t == "act" && e.u == empty.Engine.Pet.Id && e.skill == "bite"))
            throw new InvalidOperationException("无蓝的宠物应使用免费普通招式。");

        inventory.Give("mp_potion", 1);
        int potions = inventory.ItemCount("mp_potion");
        if (inventory.StoreManaPotion("mp_potion") || inventory.ItemCount("mp_potion") != potions)
            throw new InvalidOperationException("未装备药囊时不能消耗回气丹。");
        inventory.Give("herb_pouch", 1);
        if (!inventory.Equip("herb_pouch")) throw new InvalidOperationException("无法装备测试用药囊。");
        int maxMana = RoleStats.Compute(role.cls, role.lv, role.bag).maxMp;
        role.mp = maxMana - 15;
        if (!inventory.StoreManaPotion("mp_potion") || inventory.ItemCount("mp_potion") != potions - 1 ||
            role.mp != maxMana || PetService.CurrentMana(role, "fox") != 108 || role.bag.manaReserve != 177)
            throw new InvalidOperationException("储备未按人物、宠物的顺序补蓝。");

        var battle = BattleFactory.Create(role, stage, Seed);
        var events = battle.Engine.RunRound(new BattleCmd { type = "defend", petSkill = "foxfire", petTarget = 1 });
        if (!events.Any(e => e.t == "mp" && e.u == battle.Engine.Pet.Id && e.mp == 88) ||
            battle.Snapshot().units.Single(u => u.id == battle.Engine.Pet.Id).mp != 88)
            throw new InvalidOperationException("施法扣蓝或重连快照错误。");

        battle.Engine.Over = "win";
        var result = BattleSettlement.Settle(role, battle);
        if (result.petMana != 108 || role.bag.manaReserve != 157)
            throw new InvalidOperationException("战斗胜利后药囊应只补缺少的法力。");
        role.bag.manaReserve = 0;
        var noReserve = BattleFactory.Create(role, stage, Seed);
        noReserve.Engine.Pet.Mp = 0;
        noReserve.Engine.Over = "win";
        BattleSettlement.Settle(role, noReserve);
        if (BattleFactory.Create(role, stage, Seed).Engine.Pet.Mp != 0)
            throw new InvalidOperationException("没有储备时下一场不能恢复法力。");

        role.petOwn.Add("ss_1227");
        PetService.SaveMana(role, "ss_1227", 31);
        role.petAct = "ss_1227";
        if (BattleFactory.Create(role, stage, Seed).Engine.Pet.Mp != 31 ||
            PetService.CurrentMana(role, "fox") != 0)
            throw new InvalidOperationException("宠物法力未按个体分别保存。");
    }

    static void VerifyMallPouches()
    {
        const string small = "kk_100110060000", large = "kk_100110060001", potion = "hp_potion";
        var buyer = new RoleState { cls = "novice_f", lv = 75, coin = 50000, yuanbao = 10000, silverNote = 5000, bag = InventoryService.NewBag() };
        var shop = new InventoryService(buyer);
        int baseHp = RoleStats.Compute(buyer.cls, buyer.lv, buyer.bag).maxHp;
        foreach (var (id, hp, capacity) in new[] {
            (small, 50, 10000), (large, 100, 150000), ("kk_100110060002", 200, 200000),
            ("kk_100110060003", 400, 3000000), ("kk_mall_compat_4452e93cff542383", 500, 8000000) })
        {
            buyer.hp = -1;
            PetService.SaveMana(buyer, "fox", PetService.MaxMana(buyer.lv));
            var offer = GameData.MallOffers.First(x => x.item == id);
            int balance = offer.Balance(buyer);
            if (shop.BuyMall(offer.id, 2, out _) || !shop.BuyMall(offer.id, 1, out _) || shop.BuyMall(offer.id, 1, out _) ||
                !shop.Equip(id) || buyer.bag.equip["pouch"] != id || GameData.MallOffers.Where(x => x.item == id).Any(x => shop.BuyMall(x.id, 1, out _)) ||
                offer.Balance(buyer) != balance - offer.price || RoleStats.Compute(buyer.cls, buyer.lv, buyer.bag).maxHp != baseHp + hp ||
                (int)GameData.Raw["items"][id]["pouchCapacity"] != capacity || buyer.bag.pouchHealth[id] != capacity)
                throw new InvalidOperationException(offer.name + "的限购、穿戴属性或初始储量错误。");
        }

        // 已穿戴的旧档保留原药量和法力储备，只在首次进入时恢复一次。
        var legacy = new RoleState { cls = "mo_dz", lv = 11, bag = Newtonsoft.Json.JsonConvert.DeserializeObject<BagState>(
            "{\"equip\":{\"pouch\":\"kk_100110060001\"},\"pouchHealth\":{\"kk_100110060001\":1234},\"manaReserve\":17}") };
        var oldInventory = new InventoryService(legacy);
        if (!oldInventory.ApplyEquippedPouchOnLoad() || PetService.CurrentMana(legacy, "fox") != 104 ||
            legacy.bag.manaReserve != 0 || legacy.bag.pouchHealth[large] != 1234 - (104 - 17))
            throw new InvalidOperationException("旧档首次进入应先用原法力储备，再按差额扣药量。");
        PetService.SaveMana(legacy, "fox", 84);
        legacy = Newtonsoft.Json.JsonConvert.DeserializeObject<RoleState>(Newtonsoft.Json.JsonConvert.SerializeObject(legacy));
        if (new InventoryService(legacy).ApplyEquippedPouchOnLoad() || PetService.CurrentMana(legacy, "fox") != 84 || legacy.bag.pouchHealth[large] != 1147)
            throw new InvalidOperationException("旧档完成首次恢复后，重新登录不能再次扣药量。");

        // 背包只有旧版大药囊，没有任何丹药和储量字段。
        var role = new RoleState { cls = "mo_dz", lv = 11, map = "village",
            bag = Newtonsoft.Json.JsonConvert.DeserializeObject<BagState>("{\"items\":{\"kk_100110060001\":1}}") };
        var inventory = new InventoryService(role);
        int Stored() => role.bag.pouchHealth[large];
        BattleEnd Settle(string result, int hp, int mp, int pet, bool levelUp = false)
        {
            role.exp = levelUp ? Rewards.ExpNeed(role.lv) - 1 : 0;
            var battle = BattleFactory.Create(role, GameData.Stages["boar"], Seed);
            battle.Engine.Player.Hp = battle.Engine.Player.MaxHp - hp;
            battle.Engine.Player.Mp = battle.Engine.Player.MaxMp - mp;
            battle.Engine.Pet.Mp = battle.Engine.Pet.MaxMp - pet;
            battle.Engine.Over = result;
            return BattleSettlement.Settle(role, battle);
        }
        if (inventory.ApplyEquippedPouchOnLoad() || !inventory.Equip(large) || PetService.CurrentMana(role, "fox") != 104 ||
            Stored() != 149896 || role.bag.manaReserve != 0 || inventory.ApplyEquippedPouchOnLoad())
            throw new InvalidOperationException("11 级角色无丹药时装备大药囊，应立即给天狐恢复 104 点法力。");
        var stats = RoleStats.Compute(role.cls, role.lv, role.bag);
        Settle("flee", 300, 10, 20); Settle("lose", 300, 10, 20); Settle("win", 0, 0, 0);
        if (Stored() != 149896) throw new InvalidOperationException("逃跑、战败或满血满蓝获胜不能扣药量。");
        inventory.Give(potion, 2); inventory.Give("mp_potion", 1);
        int count = inventory.ItemCount(potion);
        if (inventory.StorePotion(potion) || inventory.StorePotion("mp_potion") || inventory.ItemCount(potion) != count || inventory.ItemCount("mp_potion") != 1)
            throw new InvalidOperationException("药囊放不下一整份时不能扣药。");
        var end = Settle("win", 321, 15, 20);
        if (role.hp != stats.maxHp || role.mp != stats.maxMp || end.petMana != 104 || Stored() != 149896 - 321 - 15 - 20 ||
            inventory.ItemCount(potion) != count + end.items.GetValueOrDefault(potion) || inventory.ItemCount("mp_potion") != 1)
            throw new InvalidOperationException("胜利后应按人物和宠物的实际缺口扣通用药量，不得自动消耗丹药。");
        role.bag.pouchHealth[large] = 5;
        if (Settle("win", 3, 4, 6).petMana != 98 || role.hp != stats.maxHp || role.mp != stats.maxMp - 2 || Stored() != 0)
            throw new InvalidOperationException("药量不足应先补气血，再补人物法力，最后补出战宠物法力。");
        role.bag.pouchHealth[large] = 9;
        if (Settle("win", 3, 4, 6).petMana != 100 || role.mp != stats.maxMp || Stored() != 0 ||
            Settle("win", 3, 4, 6).petMana != 98 || role.hp != stats.maxHp - 3 || role.mp != stats.maxMp - 4 || Stored() != 0)
            throw new InvalidOperationException("药量仅剩两点可补宠物时不得超支，耗尽后也不能免费恢复。");
        count = inventory.ItemCount(potion);
        if (!inventory.StorePotion(potion) || inventory.ItemCount(potion) != count - 1 || Stored() != 600 ||
            !inventory.StorePotion("mp_potion") || inventory.ItemCount("mp_potion") != 0 || Stored() != 900 || role.bag.manaReserve != 0 ||
            role.hp != stats.maxHp - 3 || role.mp != stats.maxMp - 4 || PetService.CurrentMana(role, "fox") != 98)
            throw new InvalidOperationException("手动存入金创药和回气丹应只补充通用药量。");
        inventory.Give(small, 1);
        if (!inventory.Unequip("pouch") || inventory.StorePotion(potion) || Settle("win", 10, 15, 20).petMana != 84 || Stored() != 900 ||
            !inventory.Equip(small) || role.bag.pouchHealth[small] != 10000 - 50 - 10 - 15 - 20 || PetService.CurrentMana(role, "fox") != 104)
            throw new InvalidOperationException("卸下后不能自动恢复，换装时应消耗新药囊的独立药量。");
        role.bag = Newtonsoft.Json.JsonConvert.DeserializeObject<BagState>(Newtonsoft.Json.JsonConvert.SerializeObject(role.bag));
        if (!inventory.Equip(large) || role.hp != stats.maxHp || Stored() != 850)
            throw new InvalidOperationException("读档换回大药囊应保留余量，仅补两款装备的气血上限差额。");
        var upgraded = Settle("win", 400, 15, 0, true);
        if (!upgraded.levelUp || role.hp != -1 || role.mp != -1 || upgraded.petMana != 108 || Stored() != 846)
            throw new InvalidOperationException("人物升级已回满，只需消耗 4 点药量补足宠物新增的法力上限。");
        inventory.Give("herb_pouch", 1); role.hp = 1;
        if (!inventory.Equip("herb_pouch") || inventory.PouchHeal() != 150 || Stored() != 846)
            throw new InvalidOperationException("草药袋应保留原有固定回血效果。");
        Console.WriteLine("商城药囊：无丹药装备与战后恢复、旧档兼容、药量扣减及换装通过。");
    }

    static void VerifyQuickMana()
    {
        const string potion = "mp_potion";
        var role = new RoleState { cls = "mo_dz", lv = 12, mp = 0, bag = InventoryService.NewBag() };
        var inventory = new InventoryService(role);
        role.bag.items.Remove(potion);
        if (inventory.QuickMana() || role.mp != 0 || PetService.CurrentMana(role, "fox") != 0)
            throw new InvalidOperationException("无药时不能快捷补蓝。");

        inventory.Give(potion, 4);
        role.bag.manaReserve = 18;
        if (!inventory.QuickMana() || inventory.ItemCount(potion) != 3 || role.mp != 192 ||
            PetService.CurrentMana(role, "fox") != 108 || role.bag.manaReserve != 18)
            throw new InvalidOperationException("快捷补蓝应先补宠物、剩余补人物，不动药囊储备。");
        var battle = BattleFactory.Create(role, GameData.Stages["boar"], Seed);
        var events = battle.Engine.RunRound(new BattleCmd { type = "defend", petSkill = "foxfire", petTarget = 1 });
        if (!events.Any(e => e.t == "act" && e.u == battle.Engine.Pet.Id && e.skill == "foxfire") || battle.Engine.Pet.Mp != 88)
            throw new InvalidOperationException("快捷补蓝后应能释放灵狐焚天。");

        int max = RoleStats.Compute(role.cls, role.lv, role.bag).maxMp;
        role.mp = max - 5;
        if (!inventory.QuickMana() || role.mp != max || inventory.ItemCount(potion) != 2 ||
            inventory.QuickMana() || inventory.ItemCount(potion) != 2)
            throw new InvalidOperationException("宠物已满时只补人物，双方满蓝时不扣药。");
        role.mp = -1;
        role.petOwn.Add("ss_1227"); role.petAct = "ss_1227";
        PetService.SaveMana(role, "fox", 9);
        if (!inventory.QuickMana() || PetService.CurrentMana(role, "ss_1227") != 108 ||
            PetService.CurrentMana(role, "fox") != 9 || role.mp != -1 || inventory.ItemCount(potion) != 1)
            throw new InvalidOperationException("人物满蓝时应只给当前出战宠物补蓝。");
        Console.WriteLine("快捷回气丹：出战宠物优先、单次扣药、法力上限和施法验证通过。");
    }

    static void VerifyAutoPlayerSkills()
    {
        BattleEngine Create(string cls, int mana, params string[] learned)
        {
            var role = new RoleState { cls = cls, lv = 11, mp = mana, bag = InventoryService.NewBag() };
            foreach (string id in learned) role.skl[id] = 1;
            var stage = new StageDef { id = "auto-player", enemies = Enumerable.Repeat("boar", 3).ToList() };
            var battle = BattleFactory.Create(role, stage, Seed).Engine;
            foreach (var foe in battle.Units.Where(u => u.Side == "enemy")) foe.Hp = foe.MaxHp = 100000;
            return battle;
        }

        void Check(BattleEngine battle, string expected, int remaining, BattleCmd manual = null)
        {
            var events = battle.RunRound(manual ?? new BattleCmd { type = "auto" });
            var action = events.FirstOrDefault(e => e.u == battle.Player.Id && (e.t == "act" || e.t == "defend"));
            if ((action?.skill ?? action?.t) != expected || battle.Player.Mp != remaining)
                throw new InvalidOperationException($"人物第 {battle.Round} 回合应使用 {expected}，剩余法力 {remaining}。");
        }

        foreach (string cls in new[] { "mo_dz", "mo_dz_m" })
        {
            var battle = Create(cls, 120, "potian_zs", "menghu_zs");
            Check(battle, "potian_zs", 75);
            Check(battle, "menghu_zs", 45);
            Check(battle, "potian_zs", 0);
            Check(battle, "attack", 0);
        }
        Check(Create("mo_dz", 30), "menghu_zs", 0);
        Check(Create("mo_dz", 29), "attack", 29);
        Check(Create("mo_dz", 90, "menghu_zs"), "menghu_zs", 60);
        var onlyRoar = Create("mo_dz", 90, "potian_zs");
        foreach (var foe in onlyRoar.Units.Where(u => u.Side == "enemy")) foe.St["vuln"] = new BStatus { turns = 3 };
        Check(onlyRoar, "potian_zs", 45);
        Check(onlyRoar, "attack", 45);

        var injured = Create("mo_ms", 120, "lianzhan", "kuanglong");
        injured.Player.Hp = injured.Player.MaxHp / 3;
        Check(injured, "attack", 120);
        Check(Create("dao_ty", 200, "fanhun", "lingmai_ty"), "attack", 200);
        Check(Create("novice_f", 60), "pokong", 0);
        Check(Create("novice_m", 110), "zongheng", 0);
        var novice = Create("novice_f", 110);
        novice.Player.Hp = novice.Player.MaxHp / 4;
        Check(novice, "ningshen", 30);
        var manual = Create("mo_dz", 120);
        Check(manual, "attack", 120, new BattleCmd { type = "skill", skill = "attack" });
        Check(manual, "defend", 120, new BattleCmd { type = "defend" });
        manual.Player.Alive = false;
        Check(manual, null, 120);
        Console.WriteLine("人物自动：门派选招、冷却换招、法力边界、新手技能和手动指令验证通过。");
    }

    static void VerifyAutoPetSkills()
    {
        BattleEngine Create(string id, int mana)
        {
            var role = new RoleState { cls = "novice_f", lv = 12, bag = InventoryService.NewBag(), petAct = id };
            if (id != "fox") role.petOwn.Add(id);
            PetService.SaveMana(role, id, mana);
            var engine = BattleFactory.Create(role, GameData.Stages["boar"], Seed).Engine;
            foreach (var foe in engine.Units.Where(u => u.Side == "enemy")) foe.Hp = foe.MaxHp = 100000;
            return engine;
        }

        void Check(BattleEngine engine, string expected, int remaining, string manual = null)
        {
            var events = engine.RunRound(new BattleCmd { type = "auto", petSkill = manual });
            var pet = engine.Pet;
            var action = events.FirstOrDefault(e => e.u == pet.Id && (e.t == "act" || e.t == "defend"));
            if ((action?.skill ?? action?.t) != expected || pet.Mp != remaining)
                throw new InvalidOperationException($"宠物第 {engine.Round} 回合应使用 {expected}，剩余法力 {remaining}。");
        }

        var fox = Create("fox", 60);
        Check(fox, "foxfire", 40);
        Check(fox, "foxfire", 20);
        Check(fox, "foxfire", 0);
        Check(fox, "bite", 0);
        Check(Create("fox", 19), "bite", 19);
        var manual = Create("fox", 20);
        Check(manual, "bite", 20, "bite");
        manual.Player.Alive = false;
        Check(manual, "defend", 20, "defend");
        Check(manual, "foxfire", 0);

        var dragon = Create("ss_1227", 60);
        Check(dragon, "ss_kl", 30);
        Check(dragon, "ss_sl_bw", 0);
        var demon = Create("ss_1221", 60);
        Check(demon, "ss_qk", 30);
        Check(demon, "ss_hit", 30);
        var guard = Create("ss_1225", 30);
        guard.Pet.Absorb = 2;
        Check(guard, "ss_sg", 0);
        var snake = Create("ss_1223", 30);
        snake.Pet.Guard = 2;
        Check(snake, "ss_sx", 0);
        Console.WriteLine("宠物自动：连续施法、法力边界、冷却换招、防护状态及手动指令验证通过。");
    }

    static void VerifyFoxfireTargets()
    {
        var role = new RoleState { cls = "novice_f", lv = 12, bag = InventoryService.NewBag() };
        PetService.SaveMana(role, "fox", PetService.MaxMana(role.lv));
        for (int living = 1; living <= 7; living++)
        {
            var stage = new StageDef { id = "foxfire-test", enemies = Enumerable.Repeat("boar", living + 1).ToList() };
            var battle = BattleFactory.Create(role, stage, Seed);
            var fallen = battle.Engine.Units.First(u => u.Side == "enemy");
            fallen.Alive = false;
            fallen.Hp = 0;
            var expected = battle.Engine.Units.Where(u => u.Side == "enemy" && u.Alive).Take(6).Select(u => u.Id).ToArray();
            var action = battle.Engine.RunRound(new BattleCmd { type = "defend", petSkill = "foxfire" })
                .Single(e => e.t == "act" && e.u == battle.Engine.Pet.Id && e.skill == "foxfire");
            if (!action.ts.SequenceEqual(expected) || action.ts.Length != Math.Min(living, 6))
                throw new InvalidOperationException("灵狐焚天应只选择最多六个存活敌人。");
        }
        Console.WriteLine("灵狐焚天：已验证 1～7 个存活敌人的选敌、六目标上限和跳过倒地敌人。");
    }

    static void VerifySoulStrike()
    {
        var role = new RoleState { cls = "novice_f", lv = 50, bag = InventoryService.NewBag(), petAct = "ss_1224" };
        role.petOwn.Add("ss_1224");
        PetService.SaveMana(role, "ss_1224", PetService.MaxMana(role.lv));

        for (int living = 1; living <= 6; living++)
        {
            foreach (bool killPrimary in new[] { false, true })
            {
                var stage = new StageDef { id = "soul-test", enemies = Enumerable.Repeat("boar", living + 1).ToList() };
                var battle = BattleFactory.Create(role, stage, Seed);
                var enemies = battle.Engine.Units.Where(u => u.Side == "enemy").ToArray();
                var pet = battle.Engine.Pet;
                pet.Spd = 10000;
                pet.Crit = 0;
                pet.Matk = 1000;
                foreach (var enemy in enemies)
                {
                    enemy.Hp = enemy.MaxHp = 4000;
                    enemy.Dodge = 0;
                    enemy.Mdef = 0;
                }
                enemies[0].Alive = false;
                enemies[0].Hp = 0;
                var primary = enemies[enemies.Length - 1];
                if (killPrimary) primary.Hp = 1;
                int initialMana = pet.Mp;
                var events = battle.Engine.RunRound(new BattleCmd { type = "defend", petSkill = "ss_ts", petTarget = primary.Id });
                var attacks = events.Where(e => e.t == "act" && e.u == pet.Id && e.skill == "ss_ts").ToArray();
                var first = attacks.First().ts;
                var second = first.Where(id => !killPrimary || id != primary.Id).ToArray();
                if (attacks[0].followUp || first.Length != Math.Min(3, living) || first[0] != primary.Id || first.Distinct().Count() != first.Length ||
                    first.Contains(enemies[0].Id) || attacks.Length != (second.Length > 0 ? 2 : 1) ||
                    (second.Length > 0 && (!attacks[1].followUp || !attacks[1].ts.SequenceEqual(second))) ||
                    events.Count(e => e.t == "mp" && e.u == pet.Id) != 1 || pet.Mp != initialMana - 30 ||
                    events.Count(e => e.t == "hit" && e.skill == "ss_ts") != first.Length + second.Length ||
                    events.Any(e => e.t == "status" && e.st == "dd"))
                    throw new InvalidOperationException("天魔噬魂的选敌、追击或法力消耗错误。");
            }
        }
        Console.WriteLine("天魔噬魂：验证最多三目标、两段伤害、倒地跳过和法力只扣一次。");
    }

    static string RunBattle()
    {
        var role = new RoleState
        {
            id = "smoke", name = "回放角色", cls = "novice_f", lv = 5,
            map = "village", hp = 500, bag = InventoryService.NewBag()
        };
        PetService.SaveMana(role, "fox", PetService.MaxMana(role.lv));
        var battle = BattleFactory.Create(role, GameData.Stages["boar"], Seed);
        var inventory = new InventoryService(role);
        battle.Engine.ItemUse = id => inventory.UseInBattle(id, out int hp, out int mp) ? new[] { hp, mp } : null;

        var output = new StringBuilder().Append("seed=").Append(Seed).Append(" stage=").Append(battle.StageId).Append('\n');
        while (battle.Engine.Over == null)
        {
            if (battle.Engine.Round >= 100) throw new InvalidOperationException("战斗在 100 回合内未结束。");
            var cmd = battle.Engine.Round == 0
                ? new BattleCmd { type = "item", skill = "hp_potion" }
                : new BattleCmd { type = "skill", skill = "attack", target = 1 };
            var events = battle.Engine.RunRound(cmd);
            output.Append("round ").Append(battle.Engine.Round).Append(" | ")
                .Append(string.Join(" | ", events.Skip(1).Select(Describe))).Append('\n');
        }

        var end = BattleSettlement.Settle(role, battle);
        string drops = string.Join(",", end.items.OrderBy(item => item.Key, StringComparer.Ordinal)
            .Select(item => item.Key + "=" + item.Value));
        output.Append("result=").Append(end.result).Append(" exp=").Append(end.exp).Append(" coin=").Append(end.coin)
            .Append(" drops=").Append(drops.Length == 0 ? "-" : drops).Append('\n');
        return output.ToString();
    }

    static string Describe(BattleEvent e)
    {
        switch (e.t)
        {
            case "act": return $"act {e.u} {e.skill} -> {string.Join(",", e.ts ?? Array.Empty<int>())}";
            case "hit": return $"hit {e.u} -{e.v} hp={e.hp}" + (e.crit ? " crit" : "");
            case "heal": return $"heal {e.u} +{e.v} hp={e.hp}";
            case "mp": return $"mp {e.u}={e.mp}";
            case "status": return $"status {e.u} {e.st} {e.turns}";
            case "unstatus": return $"unstatus {e.u} {e.st}";
            default: return $"{e.t} {e.u}" + (string.IsNullOrEmpty(e.text) ? "" : " " + e.text);
        }
    }
}
