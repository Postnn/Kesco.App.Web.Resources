using Clayzor.Lib.Entities.Resources;
using Clayzor.Lib.Web.Controls.Components.Tree.DataSources;
using Clayzor.Lib.Web.Controls.Components.Tree.Models;
using Clayzor.Lib.Web.Controls.Components.Tree.State;
using Dapper;
using System.Globalization;

namespace Kesco.App.Web.Resources.Services;

/// <summary>Источник ClayTree. Фильтр отдаёт плоскую выдачу с путями, раскрытие — полный уровень.</summary>
public sealed class ResourceTree : IClayTreeDataSource, IClayTreeStateStore
{
    private readonly IClayTreeStateStore _store;
    private ResourceQuery _query;
    private readonly Dictionary<int, ResourceNode> _loaded = new();
    private int _generation;
    private bool _filterFollowup;

    /// <summary>Раскрытые ветви текущего окна.</summary>
    public Func<IReadOnlySet<string>>? OpenBranches { get; init; }

    /// <summary>Состояние именно этого окна перед ручным обновлением.</summary>
    public ClayTreeState? RefreshState { get; set; }

    /// <summary>Синхронизация карточки по мере восстановления выделенного уровня.</summary>
    public Func<ResourceNode, Task>? RestoreCard { get; init; }

    /// <summary>Текущее выделение ClayTree.</summary>
    public Func<int?>? SelectedId { get; init; }

    /// <summary>Загрузка актуального снимка страницы.</summary>
    public Func<string?, DynamicParameters, int, Task>? Search { get; init; }

    /// <summary>Читает только непосредственных детей раскрываемой ветви.</summary>
    public Func<int, CancellationToken, Task<ResourceNode[]>>? Children { get; init; }

    /// <summary>Сведения об узле из текущего набора загруженных уровней.</summary>
    public ResourceNode? Find(int id) => _loaded.GetValueOrDefault(id);

    /// <summary>Обновляет данные карточки с сохранением границ и признаков поиска.</summary>
    public ResourceNode? UpdateCard(ResourceNode card)
    {
        if (!_loaded.TryGetValue(card.Id, out var old)) return null;
        return _loaded[card.Id] = old.WithCard(card);
    }

    /// <summary>Цель перестановки внутри загруженной группы.</summary>
    public ResourceNode? FindSibling(int parent, long left) =>
        _loaded.Values.FirstOrDefault(x => x.Parent == parent && x.Left == left);

    /// <summary>Выдача без посторонних узлов в счётчике.</summary>
    public ResourceResult Result { get; private set; }

    /// <summary>Создаёт источник с независимым состоянием текущей формы.</summary>
    public ResourceTree(ResourceResult result, ResourceQuery query, IClayTreeStateStore store)
    {
        _store = store;
        _query = query;
        Result = result;
        SetResult(result, query);
    }

    /// <summary>Сохраняет полные уровни отдельно от сокращённого набора фильтра.</summary>
    public void SetResult(ResourceResult result, ResourceQuery query)
    {
        Result = result;
        _query = query;
        _generation++;
        _loaded.Clear();
        foreach (var row in result.Nodes) _loaded[row.Id] = row;
    }

    private ClayTreeNode Map(ResourceNode row, ClayTreeNode? parent, bool branch = false) => new()
    {
        Id = row.Id.ToString(CultureInfo.InvariantCulture), RawId = row.Id,
        ParentId = row.Parent, Parent = parent, Left = row.Left, Right = row.Right,
        Text = row.Name,
        Level = (parent?.Level ?? -1) + 1, HasChildren = row.HasChildren || branch,
        IsMatch = _query.HasTreeFilter ? Result.Matches.Contains(row.Id) : row.TextMatch, HasMatchChildren = branch,
        IsLoaded = branch, IsExpanded = branch
    };

    /// <inheritdoc />
    public async Task<ClayTreeLoadResult> LoadFilteredAsync(string whereClause, DynamicParameters dp, int max,
        CancellationToken ct = default)
    {
        if (Search != null) await Search(whereClause, dp, max);
        ct.ThrowIfCancellationRequested();
        _filterFollowup = true;
        var parents = Result.Nodes.Select(x => x.Parent).ToHashSet();
        return new(Result.Nodes.Select(x => Map(x, null, parents.Contains(x.Id))).ToArray());
    }

    /// <inheritdoc />
    public async Task<ClayTreeLoadResult> LoadLevelAsync(ClayTreeLoadRequest request, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Parent == null)
        {
            // После плоской выдачи ClayTree запрашивает дополнительные корни, как у Locations.
            if (_filterFollowup)
            {
                _filterFollowup = false;
                return new([]);
            }
            if (Search != null) await Search(null, new DynamicParameters(), 100);
        }
        if (request.Parent == null)
        {
            var roots = Result.Nodes.Where(x => x.Parent == null || !_loaded.ContainsKey(x.Parent.Value));
            return new(roots.Select(x => Map(x, null)).ToArray());
        }
        var parent = ResourceScope.Code(request.Parent.Id);
        // Путь уже пришёл из запроса resID. На предках не подгружаем соседние ветви.
        // У самого выбранного узла и ниже действует обычная ленивая загрузка.
        if (_query.Restore != null && Result.Nodes.Any(x => x.Id == parent && !x.TextMatch))
            return new(Result.Nodes.Where(x => x.Parent == parent).Select(x => Map(x, request.Parent)).ToArray());
        var generation = _generation;
        ResourceNode[] rows;
        try
        {
            rows = Children == null ? _loaded.Values.Where(x => x.Parent == parent).ToArray() : await Children(parent, ct);
        }
        catch (Microsoft.Data.SqlClient.SqlException) { return new([]); }
        catch (FormatException e) { return new([], e.Message); }
        if (generation != _generation || ct.IsCancellationRequested) return new([]);
        foreach (var child in _loaded.Values.Where(x => x.Parent == parent).ToArray()) _loaded.Remove(child.Id);
        foreach (var child in rows) _loaded[child.Id] = child;
        if (RestoreCard != null && SelectedId?.Invoke() is int selected && rows.FirstOrDefault(x => x.Id == selected) is { } restored)
            await RestoreCard(restored);
        return new(rows.Select(x => Map(x, request.Parent)).ToArray());
    }

    /// <inheritdoc />
    public async Task<ClayTreeState?> LoadAsync(string treeId, CancellationToken ct = default)
    {
        if (_query.HasTreeFilter) return null;
        if (_query.Restore is not int id)
        {
            var state = RefreshState ?? await _store.LoadAsync(treeId, ct);
            RefreshState = null;
            if (state != null && RestoreCard != null && int.TryParse(state.SelectedIds.FirstOrDefault(), out var selected)
                && Find(selected) is { } row) await RestoreCard(row);
            return state;
        }
        return new ClayTreeState
        {
            ExpandedIds = Result.Nodes.Where(x => !Result.Matches.Contains(x.Id) || x.Id == id)
                .Select(x => x.Id.ToString(CultureInfo.InvariantCulture)).ToHashSet(),
            SelectedIds = [id.ToString(CultureInfo.InvariantCulture)]
        };
    }

    /// <inheritdoc />
    public Task SaveAsync(string treeId, ClayTreeState state, CancellationToken ct = default)
    {
        if (_query.HasTreeFilter || _query.Restore != null || _query.Persons.Enabled) return Task.CompletedTask;
        state.ExpandedIds = OpenBranches?.Invoke().ToHashSet() ?? [];
        return _store.SaveAsync(treeId, state, ct);
    }
}