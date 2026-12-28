using Clayzor.Lib.Web.Controls.Services;
using Clayzor.Lib.Entities.Resources;
using System.Globalization;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Способ завершения окна выбора. V3 и 1С остаются отдельными сценариями Legacy.</summary>
public enum ResourceReturn
{
    /// <summary>Обычный просмотр.</summary>
    Browse,
    /// <summary>Адресный возврат ClaySelect.</summary>
    Clay,
    /// <summary>POST для совместимого клиента.</summary>
    Mvc,
    /// <summary>Клиент с прежним оконным протоколом.</summary>
    Legacy,
    /// <summary>Бухгалтерский экспорт.</summary>
    Accounting
}

/// <summary>Снимок входных ограничений окна Search.aspx. Параметры декодируются один раз.</summary>
public sealed record ResourceEntry(int Clid, ResourceScope Scope, string Text, int? Restore, bool Contains,
    int[]? Organisations, ResourceReturn Return, string? RequestId)
{
    /// <summary>Выбор нескольких ресурсов.</summary>
    public bool Multiple { get; init; }
    /// <summary>Возврат с полными подписями.</summary>
    public bool Items { get; init; }
    /// <summary>Исходные отметки вне временного фильтра.</summary>
    public int[] Selected { get; init; } = [];

    /// <summary>Разбирает параметры именно страницы, не язык searchParams сервиса.</summary>
    public static ResourceEntry Parse(Uri address, IConfiguration config)
    {
        var query = ClayPageQuery.Parse(address, "clid", "resID", "ResourceHowSearch", "requestId", "returnOrigin",
            "returnAck", "mvc", "callbackUrl", "callbackKey", "control", "return", "buh1s", "search", "returnFormat", "selectedid", "selectedids");
        var (scope, orgs) = Clayzor.Lib.Web.DBSelect.Equipment.ResourceWindowScope.Parse(address);
        string? Read(string key) => query.TryGetValue(key, out var value) ? value.ToString() : null;
        if (!int.TryParse(Read("clid") ?? "0", NumberStyles.None, CultureInfo.InvariantCulture, out var clid))
            throw new FormatException("Неверный код клиента.");
        int? restore = Read("resID") is { } id ? ResourceScope.Code(id) : null;
        var how = Read("ResourceHowSearch") ?? config["ResourceHowSearch"] ?? "0";
        if (how is not ("0" or "1")) throw new FormatException("Неверный режим поиска.");
        var request = Read("requestId");
        var clay = request != null || query.ContainsKey("returnOrigin") || query.ContainsKey("returnAck");
        var mvc = new[] { "mvc", "callbackUrl", "callbackKey", "control" }.Any(query.ContainsKey);
        var mode = Read("return");
        var result = mode switch
        {
            null or "0" when !clay && !mvc && !query.ContainsKey("buh1s") => ResourceReturn.Browse,
            "1" or "2" when !query.ContainsKey("buh1s") && !mvc && clay => ResourceReturn.Clay,
            "1" when !query.ContainsKey("buh1s") && mvc && !clay => ResourceReturn.Mvc,
            "1" when !query.ContainsKey("buh1s") && !clay && !mvc => ResourceReturn.Legacy,
            "3" when !clay && !mvc && Read("buh1s") is { Length: > 0 } number && number.All(char.IsAsciiDigit)
                => ResourceReturn.Accounting,
            _ => throw new FormatException("Неверный или конфликтующий режим возврата ресурса.")
        };
        if (result == ResourceReturn.Clay)
        {
            var origin = Read("returnOrigin");
            if (!Guid.TryParseExact(request, "N", out _) ||
                !ClayReturnOrigins.Allows(address, origin, ClayReturnOrigins.For(config, "Resources")))
                throw new FormatException("Не подтверждён адрес вызывающего окна.");
        }
        if (result == ResourceReturn.Mvc && (Read("mvc") is not (null or "1" or "4") ||
            string.IsNullOrWhiteSpace(Read("callbackUrl")) || string.IsNullOrWhiteSpace(Read("control"))))
            throw new FormatException("Неполный адрес возврата MVC.");
        if (Read("returnFormat") is not (null or "items" or "ids") ||
            Read("returnAck") is not (null or "1") ||
            (Read("returnFormat") != null && result != ResourceReturn.Clay) ||
            (mode == "2" && Read("selectedid") != null && Read("selectedids") != null))
            throw new FormatException("Конфликт параметров выбора.");
        return new(clid, scope, Read("search") ?? "", restore, how == "1", orgs, result, request)
        {
            Multiple = mode == "2", Items = Read("returnFormat") == "items",
            Selected = mode == "2" ? Clayzor.Lib.Entities.Tree.BranchChoice.Codes(Read("selectedids") ?? Read("selectedid")) : []
        };
    }

    /// <summary>Применяет настройки текущего CLID перед списками из адреса окна.</summary>
    public ResourceQuery Initial(IReadOnlyDictionary<string,string> settings)
    {
        var saved = settings.GetValueOrDefault("ResourceOrgList");
        var ids = Organisations ?? (string.IsNullOrWhiteSpace(saved) ? Array.Empty<int>() : ResourceScope.Codes(saved));
        var all = bool.TryParse(settings.GetValueOrDefault("ResourceOrgCriteria"), out var and) && and;
        var contains = settings.GetValueOrDefault("ResourceHowSearch") switch
        {
            "1" => true, "0" => false, _ => Contains
        };
        return new(Scope, new ResourcePersons(ids.Length > 0, all, ids), Restore == null ? Text : "", contains, Restore);
    }
}
