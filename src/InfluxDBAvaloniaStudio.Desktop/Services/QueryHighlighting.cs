using System.Xml;
using System.Xml.Linq;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using CymaticLabs.InfluxDB.Data;

namespace InfluxDBAvaloniaStudio.Desktop.Services;

public static class QueryHighlighting
{
    public static IHighlightingDefinition Create(QueryLanguage language, bool dark)
    {
        XNamespace ns = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";
        var keywords = language == QueryLanguage.Flux
            ? new[] { "from", "range", "filter", "map", "group", "aggregateWindow", "yield", "limit", "sort", "keep", "drop", "import", "option", "true", "false", "and", "or", "not", "fn" }
            : new[] { "SELECT", "FROM", "WHERE", "GROUP", "BY", "ORDER", "LIMIT", "OFFSET", "SHOW", "MEASUREMENTS", "DATABASES", "TABLES", "TIME", "AS", "AND", "OR", "NOT", "NULL", "TRUE", "FALSE", "COUNT", "MEAN", "SUM", "AVG", "MIN", "MAX", "DISTINCT", "JOIN", "ON", "INTERVAL", "DESC", "ASC" };
        var definition = new XElement(ns + "SyntaxDefinition", new XAttribute("name", language.ToString()),
            Color("Keyword", dark ? "#8CC9FF" : "#155AAD"), Color("String", dark ? "#A4D7B3" : "#256B3D"),
            Color("Comment", dark ? "#94A3B8" : "#627183"), Color("Number", dark ? "#EAC78B" : "#8C4B13"),
            new XElement(ns + "RuleSet", new XAttribute("ignoreCase", language != QueryLanguage.Flux),
                Span("Comment", language == QueryLanguage.Flux ? "//" : "--", "$"),
                Span("String", "\"", "\""), Span("String", "'", "'"),
                new XElement(ns + "Keywords", new XAttribute("color", "Keyword"), keywords.Select(k => new XElement(ns + "Word", k))),
                new XElement(ns + "Rule", new XAttribute("color", "Number"), @"\b\d+(\.\d+)?\b")));
        using var reader = definition.CreateReader();
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);

        XElement Color(string name, string color) => new(ns + "Color", new XAttribute("name", name), new XAttribute("foreground", color));
        XElement Span(string color, string begin, string end) => new(ns + "Span", new XAttribute("color", color), new XElement(ns + "Begin", begin), new XElement(ns + "End", end));
    }
}
