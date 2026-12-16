using Clayzor.Lib.DALC;
using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.Controls.Components.Select;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Поиск сотрудников для предоставления прав на ресурсы через DS_user.</summary>
internal sealed class ResourceEmployees(DbManager users) : IClaySelectDataSource<ResourceOption, int?>
{
    /// <inheritdoc />
    public async Task<ClaySelectResult<ResourceOption>> SearchAsync(ClaySelectSearchRequest request, CancellationToken token = default)
    {
        var rows = (await ResourceRights.EmployeesAsync(users, null, request.SearchText ?? "", request.Limit + 1, token)).ToList();
        return new() { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit };
    }

    /// <inheritdoc />
    public async Task<ResourceOption?> GetByIdAsync(int? id, CancellationToken token = default) =>
        id > 0 ? (await ResourceRights.EmployeesAsync(users, id, "", 1, token)).SingleOrDefault() : null;
}
