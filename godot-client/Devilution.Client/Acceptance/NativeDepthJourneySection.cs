using System;

namespace Devilution.Client.Acceptance
{
    /** Shared C# 5 policy: the PowerShell launcher and managed journey use the same section bounds. */
    public static class NativeDepthJourneySection
    {
        public sealed class Plan
        {
            public string Name { get; private set; }
            public uint StartDepth { get; private set; }
            public uint TargetDepth { get; private set; }
            public uint FirstFightDepth { get; private set; }
            public string HeroFile { get; private set; }
            public bool NeedsDeepProfile { get { return StartDepth >= 9; } }
            public uint RequiredTownWarp { get { return StartDepth == 1 ? 0U : 1U << (int)((StartDepth - 5) / 4); } }
            internal Plan(string name, uint start, uint target, uint first)
            {
                Name = name; StartDepth = start; TargetDepth = target; FirstFightDepth = first;
                HeroFile = "warrior-l" + (start + 3) + ".json";
            }
        }

        public static uint StartDepth(string section)
        {
            switch ((section ?? "Cathedral").ToLowerInvariant()) {
            case "cathedral": return 1;
            case "catacombs": return 5;
            case "caves": return 9;
            case "hell": return 13;
            default: throw new ArgumentException("Unknown native dungeon section: " + section);
            }
        }

        public static string NameForDepth(uint depth)
        {
            if (depth < 1 || depth > 16) throw new ArgumentOutOfRangeException("depth");
            return depth <= 4 ? "Cathedral" : depth <= 8 ? "Catacombs" : depth <= 12 ? "Caves" : "Hell";
        }

        public static Plan Resolve(string section, uint target, bool explicitTarget, uint firstFight, bool explicitFirstFight,
            bool requireSarcophagus, bool requireDoor, bool requireShrine, bool requireTheme)
        {
            if (string.IsNullOrEmpty(section))
                section = explicitTarget ? NameForDepth(target) : requireDoor || requireShrine || requireTheme ? "Catacombs" : "Cathedral";
            var start = StartDepth(section);
            section = NameForDepth(start);
            target = explicitTarget ? target : start + 3;
            // Older callers passed FirstFightDepth=1 for deep runs. Their first kill is now the section's first floor.
            firstFight = explicitFirstFight ? Math.Max(start, firstFight) : start;
            if (target < start || target > start + 3 || firstFight > target || firstFight < start)
                throw new ArgumentException("Target/fight depths must be inside " + section + " L" + start + "-L" + (start + 3) + ".");
            if (requireSarcophagus && (start != 1 || target < 4))
                throw new ArgumentException("The required sarcophagus belongs to Cathedral L4.");
            if ((requireDoor || requireShrine || requireTheme) && start != 5)
                throw new ArgumentException("Required door/shrine/theme checks belong to the Catacombs section.");
            if (requireDoor && target < 7)
                throw new ArgumentException("The required door belongs to Catacombs L7.");
            return new Plan(section, start, target, firstFight);
        }

        public static void VerifyFloors(uint start, uint target, uint[] floors)
        {
            if (start < 1 || target < start || target > 16 || floors == null || floors.Length != target - start + 1)
                throw new InvalidOperationException("The retained checkpoint targets a different section or omits a floor.");
            for (var i = 0; i < floors.Length; i++)
                if (floors[i] != start + i)
                    throw new InvalidOperationException("The retained checkpoint omitted, reordered or substituted a section floor.");
        }

        /** Town warp entries may be farther from a required seeded object; its hard stage deadline still applies. */
        public static bool CanAttemptObjectApproach(int? steps, bool required)
        {
            return steps.HasValue && steps.Value >= 0 && (required || steps.Value <= 24);
        }

        public static bool IncludesCatacombs(uint start, uint target) { return start <= 8 && target >= 5; }
    }
}
