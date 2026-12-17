using Clayzor.Lib.Web.Controls.Services;
using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.DBSelect.Equipment;
using Microsoft.AspNetCore.WebUtilities;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Проверенный вход Resource.aspx. Корни Parent и исходный узел parentID имеют разные роли.</summary>
public sealed record ResourceCardEntry(ResourceAction Action, int Source, string Text, ResourceWindowScope Window,
    int Clid, ResourceReturn Return, string? RequestId)
{
    /// <summary>Декодирует URL однократно. Ошибка положительного ID не создаёт новую карточку.</summary>
    public static ResourceCardEntry Parse(Uri address, IConfiguration config)
    {
        var scope = ResourceWindowScope.Parse(address);
        var query = ClayPageQuery.Parse(address, "id", "new", "parentId", "copyID", "text", "search",
            "callbackUrl", "callbackKey", "control", "mvc", "return", "_clayParentRefresh");
        string? Read(string key) => query.TryGetValue(key, out var value) ? value.ToString() : null;
        var create = Read("new");
        if (create is not (null or "0" or "1")) throw new FormatException("Неверный режим создания ресурса.");
        var raw = Read("id");
        var id = raw == null || raw == "0" || raw == "" && create == "1" ? 0 : ResourceScope.Code(raw);
        var parent = Read("parentId") is { } p ? ResourceScope.Code(p) : 0;
        var copy = Read("copyID") is { } c ? ResourceScope.Codes(c)[0] : 0;
        if (Read("text") is string legacy && Read("search") is string search && legacy != search)
            throw new FormatException("Переданы разные начальные наименования.");
        var text = Read("text") ?? Read("search") ?? "";
        if (new[] { id, parent, copy }.Count(x => x > 0) > 1 || id > 0 && create == "1" ||
            (id == 0 && parent == 0 && copy == 0 && create != "1" && raw != "0" && !query.ContainsKey("text") && !query.ContainsKey("search")))
            throw new FormatException("Укажите один источник карточки ресурса.");
        var action = id > 0 ? ResourceAction.Open : parent > 0 ? ResourceAction.Child :
            copy > 0 ? ResourceAction.Copy : ResourceAction.New;

        var mvc = new[] { "callbackUrl", "callbackKey", "control", "mvc" }.Any(query.ContainsKey);
        if (mvc && !query.ContainsKey("return"))
            address = new Uri(QueryHelpers.AddQueryString(address.AbsoluteUri, "return", "1"));
        var entry = ResourceEntry.Parse(address, config);
        if (entry.Return == ResourceReturn.Accounting ||
            (query.ContainsKey("_clayParentRefresh") && entry.Return != ResourceReturn.Browse))
            throw new FormatException("Несовместимые режимы открытия карточки.");
        return new(action, Math.Max(id, Math.Max(parent, copy)),
            action is ResourceAction.New or ResourceAction.Child ? text : "", scope, entry.Clid, entry.Return, entry.RequestId);
    }
}
