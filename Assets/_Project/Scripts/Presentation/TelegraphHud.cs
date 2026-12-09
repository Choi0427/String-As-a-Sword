using System;
using System.Collections.Generic;
using StringAsASword.Combat;
using UnityEngine;

namespace StringAsASword.Presentation
{
    /// <summary>Pure telegraph reading rules shared by the HUD and the board marks.</summary>
    public static class TelegraphHud
    {
        // A failed guard reads as a plain HIT, the same as any other hit.
        public const string Blocked = "BLOCK", Hit = "HIT";

        // Two kinds on screen: a strong attack (a guard does not protect) takes the gold of the attack edge;
        // a normal one, guard-only included, keeps the caller's own colour.
        public static Color ResponseColor(AttackResponse response, Color normal)
            => response == AttackResponse.DodgeOnly ? new Color(1f, .72f, .25f) : normal;

        // A guard that was ignored is both a hit and a guard record, so it has to be read before the plain hit.
        public static string OutcomeText(NoteRecord record)
            => record.hit ? Hit : record.guardSuccess ? Blocked : null;

        // Later hits stay in the active list, so a cell the next hit misses still reports the hit that reaches it.
        // Equal impacts report the strictest response, as BattleSession's response events do.
        public static void MapCells(IReadOnlyList<BossTelegraph> active, int lastClosed, int[] counts, int[] soonest, AttackResponse[] responses)
        {
            Array.Clear(counts, 0, counts.Length);
            for (int i = 0; i < soonest.Length; i++) { soonest[i] = int.MaxValue; responses[i] = AttackResponse.Either; }
            for (int t = 0; t < active.Count; t++)
            {
                var attack = active[t];
                int remaining = attack.Remaining(lastClosed);
                for (int i = 0; i < 64; i++)
                {
                    if ((attack.Cells & (1UL << i)) == 0) continue;
                    counts[i]++;
                    if (remaining < soonest[i] || remaining == soonest[i] && attack.Response > responses[i])
                    { soonest[i] = remaining; responses[i] = attack.Response; }
                }
            }
        }

        /// <summary>Cells covered only by lock-on telegraphs that are still following the player (not final yet).</summary>
        public static ulong FollowingOnly(IReadOnlyList<BossTelegraph> active)
        {
            ulong following = 0, fixedCells = 0;
            for (int t = 0; t < active.Count; t++)
                if (active[t].Following) following |= active[t].Cells; else fixedCells |= active[t].Cells;
            return following & ~fixedCells;
        }

        /// <summary>
        /// Cells whose only cannot-guard attack is a lock-on (following or locked). They draw as plain tiles: a lock-on only
        /// blinks while it follows and stands still once it is fixed (decided 2026-12-10). The rule is unchanged.
        /// </summary>
        public static ulong LockOnOnly(IReadOnlyList<BossTelegraph> active)
        {
            ulong lockOn = 0, otherStrong = 0;
            for (int t = 0; t < active.Count; t++)
                if (active[t].Track > 0) lockOn |= active[t].Cells;
                else if (active[t].Response == AttackResponse.DodgeOnly) otherStrong |= active[t].Cells;
            return lockOn & ~otherStrong;
        }

        /// <summary>True when a lock-on hit stopped following at the close of <paramref name="lastClosed"/>.</summary>
        public static bool LockedAt(IReadOnlyList<BossTelegraph> active, int lastClosed)
        {
            for (int t = 0; t < active.Count; t++)
                if (active[t].Track > 0 && !active[t].Following && active[t].LockNote == lastClosed) return true;
            return false;
        }
    }
}
