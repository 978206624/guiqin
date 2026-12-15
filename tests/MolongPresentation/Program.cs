using System;
using System.Collections.Generic;
using GuiQin.Battle;

static BattleEvent Ev(string type, int unit = 8, string skill = null, int amount = 0, int hp = 70) =>
    new() { t = type, u = unit, skill = skill, v = amount, hp = hp };
static BattleEvent Act(int unit = 2, int target = 8, string skill = MolongSequence.Skill) =>
    new() { t = "act", u = unit, skill = skill, ts = new[] { target } };
static bool Check(params BattleEvent[] events) => MolongSequence.HasConfirmedHit(events, 0, 2, 8);
static void Assert(bool ok, string title)
{
    if (!ok) throw new InvalidOperationException(title);
    Console.WriteLine("PASS " + title);
}

Assert(Check(Act(), Ev("hit", skill: MolongSequence.Skill, amount: 30)), "matching single-target hit");
Assert(Check(Act(), Ev("float"), Ev("status"), Ev("hit", skill: MolongSequence.Skill, amount: 70, hp: 0), Ev("die")),
    "lethal hit plays once, then existing death event");
var crit = Ev("hit", skill: MolongSequence.Skill, amount: 42);
crit.crit = true;
Assert(Check(Act(), crit), "critical hit remains authoritative");
Assert(!Check(Act(), Ev("miss"), crit), "miss, block and immunity end the search");
Assert(!Check(Act(), Ev("unstatus"), Ev("heal"), crit), "absorption ends the search");
Assert(!Check(Act(), Ev("hit", skill: MolongSequence.Skill), crit), "zero damage does not trigger the storm");
Assert(!Check(Act(), Ev("hit", 9, MolongSequence.Skill, 40), crit), "cannot borrow another target hit");
Assert(!Check(Act(), Ev("hit", skill: "ss_hit", amount: 40), crit), "cannot borrow another skill hit");
Assert(!Check(Act(), Act(9), crit), "cannot borrow a hit from a later cast");
Assert(!Check(Act(), Ev("round"), Act(), crit), "round boundary isolates replay");
Assert(!Check(Act(), Ev("dot", amount: 3), crit), "adjacent tick cannot join this action");
Assert(!Check(Act(4), crit) && !Check(Act(target: 9), crit), "cast and receipt must agree on source and target");
Assert(!Check(new BattleEvent { t = "act", u = 2, skill = MolongSequence.Skill, ts = new[] { 8, 9 } }, crit),
    "the transformation is single-target only");
Assert(MolongSequence.Impact - MolongSequence.Leader > MolongSequence.Release &&
    MolongSequence.StormTail == 1.3f && MolongSequence.Reaction < MolongSequence.StormTail,
    "local charge comes before confirmed impact; residual cannot block action clock");
