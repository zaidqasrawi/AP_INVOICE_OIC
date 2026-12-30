using Microsoft.AspNetCore.Mvc.Rendering;

namespace APInvoice.Dashboard.ViewModels;

public static class Presentation
{
    public static string ReportLink(this IHtmlHelper html, string? path = null, int? page = null, string? sort = null)
    {
        var req = html.ViewContext.HttpContext.Request;
        var values = req.Query.ToDictionary(x => x.Key, x => x.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        if (page != null) values["page"] = page.ToString()!;
        if (sort != null)
        {
            values["asc"] = (values.GetValueOrDefault("sort", "date") != sort ||
                !string.Equals(values.GetValueOrDefault("asc"), "true", StringComparison.OrdinalIgnoreCase)).ToString();
            values["sort"] = sort;
            values.Remove("page");
        }
        return (path ?? req.PathBase + req.Path) + QueryString.Create(values.Select(kv =>
            new KeyValuePair<string, string?>(kv.Key, kv.Value)));
    }
}
