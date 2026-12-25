// Prints the drills of the online leaderboard as server/src/drills.js. Used by toolbox/server_test.py.
using System;
using System.Globalization;
using System.Web.Script.Serialization;
using AimTrainer.Core;
using AimTrainer.Online;

static class DrillList
{
    static int Main()
    {
        Console.Out.NewLine = "\n";
        Console.WriteLine("// Made from src/Core by: python toolbox/server_test.py --write-drills");
        Console.WriteLine("// max = the highest score that is believed. hits = 100 per hit and 25 off per miss, so accuracy and score");
        Console.WriteLine("// must fit together. In every drill a higher score is better.");
        Console.WriteLine("// fall = the most a score can go down within a second: 12 misses, or a median that changes.");
        Console.WriteLine("// The public board uses the same names, groups and hit counts as the app.");
        Console.WriteLine("export const DRILLS = {");
        JavaScriptSerializer json = new JavaScriptSerializer();
        foreach (ScenarioInfo i in Scenarios.All)
        {
            if (i.IsWarmup) continue;
            if (!(i.MaxScore > 0)) throw new Exception("No usable highest score for " + i.Id);
            Console.WriteLine("\t" + i.Id + ": { max: " + Math.Ceiling(i.MaxScore).ToString("0", CultureInfo.InvariantCulture)
                + ", hits: " + (i.ScoreRule == ScoreRule.Hits ? "true" : "false")
                + ", fall: " + (i.ScoreRule == ScoreRule.Reaction ? Math.Ceiling(i.MaxScore) : 300).ToString("0", CultureInfo.InvariantCulture)
                + ", name: " + json.Serialize(i.Name) + ", group: " + json.Serialize(i.Group)
                + (i.ScoreRule == ScoreRule.Count ? ", outOf: " + (i.Lives > 0 ? 0 : i.Rounds).ToString(CultureInfo.InvariantCulture) : "")
                + (i.IsTracking ? ", tracking: true" : "") + " },");
        }
        Console.WriteLine("};");
        Console.WriteLine("// Drills of the daily challenge, from src/Online/Daily.cs");
        Console.WriteLine("export const DAILY = [");
        foreach (string id in Daily.DrillIds)
        {
            ScenarioInfo i = Scenarios.Get(id);
            if (i == null || i.IsWarmup || i.IsScoped) throw new Exception("Not for the daily challenge: " + id);
            Console.WriteLine("\t\"" + id + "\",");
        }
        Console.WriteLine("];");
        return 0;
    }
}
