using Clayzor.Lib.Web.Controls.Components.Select;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Фильтрация загруженного справочника для ClaySelect.</summary>
internal sealed class ResourceChoices<T>(Func<T, int> code, Func<T, string> caption) : IClaySelectDataSource<T, int?> where T : class
{
    /// <summary>Доступные значения текущей карточки.</summary>
    public T[] Items { get; set; } = [];

    /// <inheritdoc />
    public Task<T?> GetByIdAsync(int? id, CancellationToken token = default) =>
        Task.FromResult(Items.FirstOrDefault(x => code(x) == id));

    /// <inheritdoc />
    public Task<ClaySelectResult<T>> SearchAsync(ClaySelectSearchRequest request, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var rows = Items.Where(x => caption(x).Contains(request.SearchText ?? "", StringComparison.OrdinalIgnoreCase)
            || code(x).ToString() == request.SearchText).Take(request.Limit + 1).ToList();
        return Task.FromResult(new ClaySelectResult<T> { Items = rows.Take(request.Limit).ToList(), HasMore = rows.Count > request.Limit });
    }
}
