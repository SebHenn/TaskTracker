namespace TaskTracker.Core.Services
{
    /// <summary>
    /// The one rule for what a stored label looks like and when a task carries one. Every
    /// path that writes labels (the app's text boxes, the MCP tools, loading a save file)
    /// and every filter that reads them (board, search, weekly review) goes through here,
    /// so a label typed with a stray space can't be stored in one shape and looked up in
    /// another.
    /// </summary>
    public static class LabelParser
    {
        /// <summary>Parses a comma-separated label string into trimmed, distinct labels.</summary>
        public static List<string> Parse(string? text) => Normalize(text?.Split(','));

        /// <summary>Trimmed, blanks dropped, distinct ignoring case; the first spelling wins.</summary>
        public static List<string> Normalize(IEnumerable<string?>? labels) =>
            (labels ?? Enumerable.Empty<string?>())
                .Select(label => label?.Trim() ?? "")
                .Where(label => label.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

        /// <summary>
        /// Whether <paramref name="labels"/> carries <paramref name="wanted"/>, ignoring case
        /// and surrounding whitespace. A null or blank <paramref name="wanted"/> filters
        /// nothing out.
        /// </summary>
        public static bool Has(IEnumerable<string> labels, string? wanted) =>
            string.IsNullOrWhiteSpace(wanted) || labels.Contains(wanted.Trim(), StringComparer.OrdinalIgnoreCase);
    }
}
