namespace G13Reborn.Config;

internal static class MinecraftSavedActionFilter
{
    public static bool Matches(string[] values, int sharedCount, string search,
        string[] columns, bool sharedOnly, bool assignedOnly)
    {
        if (sharedOnly && sharedCount < 2 || assignedOnly && values[2].Length == 0) return false;
        if (search.Length != 0 && !new[] { values[0], values[1], values[2], values[4] }
            .Any(value => value.Contains(search, StringComparison.OrdinalIgnoreCase))) return false;
        for (int i = 0; i < columns.Length; i++)
        {
            string query = columns[i];
            if (query.Length == 0) continue;
            if (i == 3)
            {
                if (!int.TryParse(query, out int count) || count != sharedCount) return false;
            }
            else if (!values[i].Contains(query, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}
