// Prints the drills of the online leaderboard as server/src/drills.js. Used by toolbox/server_test.py.
using System;
using System.Globalization;
using AimTrainer.Core;

static class DrillList
{
    static int Main()
    {
        Console.Out.NewLine = "\n";
        Console.WriteLine("// Made from src/Core by: python toolbox/server_test.py --write-drills");
        Console.WriteLine("// max = the highest score that is believed. hits = 100 per hit and 25 off per miss, so accuracy and score");
        Console.WriteLine("// must fit together. In every drill a higher score is better.");
        Console.WriteLine("export const DRILLS = {");
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (i.IsWarmup) continue;
            if (!(i.MaxScore > 0)) throw new Exception("No usable highest score for " + i.Id);
            Console.WriteLine("\t" + i.Id + ": { max: " + Math.Ceiling(i.MaxScore).ToString("0", CultureInfo.InvariantCulture)
                + ", hits: " + (i.ScoreRule == ScoreRule.Hits ? "true" : "false") + " },");
        }
        Console.WriteLine("};");
        return 0;
    }
}
