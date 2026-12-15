using System.Collections.Generic;

namespace GuiQin.Battle
{
    // Visual timing only. Combat values and ordering remain in the server events.
    internal static class MolongSequence
    {
        public const string Skill = "ss_qk";
        public const float PreviewOffset = .27f;
        public const float Release = 1.82f;
        public const float Impact = 2.002f;
        public const float Leader = .055f;
        public const float StormTail = 1.3f;
        public const float RecoveryEnd = 2.74f;
        public const float Reaction = .28f;

        public static bool HasConfirmedHit(IList<BattleEvent> events, int start, int actor, int target)
        {
            if (events == null || start < 0 || start >= events.Count || actor == target) return false;
            var act = events[start];
            if (act.t != "act" || act.skill != Skill || act.u != actor || act.ts == null ||
                act.ts.Length != 1 || act.ts[0] != target) return false;
            for (int i = start + 1; i < events.Count; i++)
            {
                var e = events[i];
                switch (e.t)
                {
                    case "float": case "status": case "unstatus": case "mp":
                        // Non-terminal metadata may precede ResolveHits' outcome.
                        break;
                    case "hit":
                        // Correlate the first terminal outcome, including a different
                        // recipient/skill, rather than searching past it.
                        return e.u == target && e.skill == Skill && e.v > 0;
                    default:
                        // Any other event is a boundary, including a tick, a new
                        // action/round, an absorb heal, miss, revive or death.
                        return false;
                }
            }
            return false;
        }
    }
}
