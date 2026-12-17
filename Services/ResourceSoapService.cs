using System.ServiceModel;
using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Resources;
using Microsoft.Data.SqlClient;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Контракт пяти строковых методов Resources.srv для клиентов ASMX.</summary>
[ServiceContract(Name = "srv", Namespace = "http://tempuri.org/")]
public interface IResourceSoapService
{
    /// <summary>Ресурс с единицами измерения.</summary>
    [OperationContract(Action = "http://tempuri.org/GetFullInfo")]
    Task<string> GetFullInfo(int id);

    /// <summary>Русская подпись.</summary>
    [OperationContract(Action = "http://tempuri.org/GetCaption")]
    Task<string> GetCaption(int id);

    /// <summary>Поиск единиц измерения.</summary>
    [OperationContract(Action = "http://tempuri.org/SearchUnit")]
    Task<string> SearchUnit(string searchText, string searchParams);

    /// <summary>Поиск ресурсов.</summary>
    [OperationContract(Action = "http://tempuri.org/Search")]
    Task<string> Search(string searchText, string searchParams);

    /// <summary>Упорядоченный список валют.</summary>
    [OperationContract(Action = "http://tempuri.org/GetCurrencyList")]
    Task<string> GetCurrencyList();
}

/// <summary>SOAP-транспорт. Клиенты получают строку, а не дерево XML или JSON.</summary>
public sealed class ResourceSoapService(DbManager resources, [FromKeyedServices("DS_user")] DbManager users,
    IHttpContextAccessor http) : IResourceSoapService
{
    private readonly ResourceServiceData _data = new(resources, users);

    private async Task<string> ReadAsync(Func<CancellationToken, Task<string>> read)
    {
        var request = http.HttpContext;
        if (request?.User.Identity?.IsAuthenticated != true) throw new FaultException("Доступ запрещён.");
        try { return await read(request.RequestAborted); }
        catch (Exception e) when (e is ArgumentException or FormatException or KeyNotFoundException)
        {
            throw new FaultException("Неверные параметры или недоступный ресурс.");
        }
        catch (SqlException)
        {
            // Подробности зарегистрированы DbManager, наружу не отдаём параметры доступа.
            throw new FaultException("Ошибка чтения справочника ресурсов.");
        }
    }

    /// <inheritdoc />
    public Task<string> GetFullInfo(int id) => ReadAsync(token => _data.FullInfoAsync(id, token));
    /// <inheritdoc />
    public Task<string> GetCaption(int id) => ReadAsync(token => _data.CaptionAsync(id, token));
    /// <inheritdoc />
    public Task<string> GetCurrencyList() => ReadAsync(_data.CurrenciesAsync);
    /// <inheritdoc />
    public Task<string> Search(string searchText, string searchParams) =>
        ReadAsync(token => _data.SearchAsync(searchText, searchParams, false, token));
    /// <inheritdoc />
    public Task<string> SearchUnit(string searchText, string searchParams) =>
        ReadAsync(token => _data.SearchAsync(searchText, searchParams, true, token));
}
