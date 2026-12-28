namespace GopassBwSync.Sync;

/// <summary>Prints a plan. Only names and the names of changed parts: never a value.</summary>
internal static class Report
{
    public static void Print(TextWriter output, IEnumerable<FolderPlan> plans, bool apply)
    {
        var total = 0;
        foreach (var plan in plans)
        {
            output.WriteLine($"{plan.Source} -> Bitwarden folder \"{plan.Folder}\"{(plan.FolderMissing ? " (new folder)" : "")}");
            foreach (var a in plan.Actions)
            {
                var line = a.Kind switch
                {
                    ActionKind.Create => $"  + create  {a.Name}",
                    ActionKind.Update => $"  ~ update  {a.Name}  ({string.Join(", ", a.Changes)})",
                    _ => $"  - delete  {a.Name}  (to the trash)",
                };
                output.WriteLine(line);
            }
            output.WriteLine($"  = unchanged: {plan.Unchanged}");
            foreach (var w in plan.Warnings)
            {
                output.WriteLine($"  ! {w}");
            }
            total += plan.Actions.Count;
        }

        if (!apply)
        {
            output.WriteLine(total == 0
                ? "Dry run: nothing to change."
                : $"Dry run: {total} change(s), nothing written. Run again with --apply to make them.");
        }
    }
}
