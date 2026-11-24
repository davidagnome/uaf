using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using UAF.Serialization;

namespace UAFedit.Levels;

/// <summary>One editable step-event row.</summary>
/// <remarks>
/// The row keeps the original record's attribute list because the editor does not expose it; only
/// the four scalar fields the reference's table shows are editable. An untouched row therefore
/// writes back exactly what it read.
/// </remarks>
public sealed partial class StepEventViewModel : ObservableObject
{
    private readonly StepEvent model;
    private bool loading;

    public StepEventViewModel(int index, StepEvent model)
    {
        Index = index;
        this.model = model;
        Load(model);
    }

    /// <summary>The row's position in the table, which is what the file stores.</summary>
    public int Index { get; }

    [ObservableProperty]
    private int stepCount;

    /// <summary>The event id, kept as an int for the numeric control.</summary>
    [ObservableProperty]
    private int eventId;

    [ObservableProperty]
    private int zoneMask;

    [ObservableProperty]
    private string name = string.Empty;

    /// <summary>Raised when a scalar changes, unless the change came from <see cref="Load"/>.</summary>
    public event Action? Changed;

    public void Load(StepEvent value)
    {
        loading = true;
        StepCount = value.StepCount;
        EventId = unchecked((int)value.Event);
        ZoneMask = value.ZoneMask;
        Name = value.Name;
        loading = false;
    }

    public StepEvent ToModel() => model with
    {
        StepCount = StepCount,
        Event = unchecked((uint)EventId),
        ZoneMask = ZoneMask,
        Name = Name,
    };

    partial void OnStepCountChanged(int value) => Notify();
    partial void OnEventIdChanged(int value) => Notify();
    partial void OnZoneMaskChanged(int value) => Notify();
    partial void OnNameChanged(string value) => Notify();

    private void Notify()
    {
        if (!loading)
        {
            Changed?.Invoke();
        }
    }
}

/// <summary>The level's step-event table, as editable rows.</summary>
public sealed partial class StepEventsViewModel : ObservableObject
{
    private bool loading;

    public StepEventsViewModel(IReadOnlyList<StepEvent> steps, Action changed)
    {
        ArgumentNullException.ThrowIfNull(steps);

        Changed += changed;
        Load(steps);
    }

    /// <summary>Raised after a row changes, once per edit.</summary>
    public event Action? Changed;

    public ObservableCollection<StepEventViewModel> Steps { get; } = [];

    /// <summary>The table as the level writer takes it.</summary>
    public IReadOnlyList<StepEvent> ToModels() => [.. Steps.Select(s => s.ToModel())];

    /// <summary>Replaces the rows from a level snapshot, without raising <see cref="Changed"/>.</summary>
    public void Load(IReadOnlyList<StepEvent> steps)
    {
        loading = true;
        Steps.Clear();

        for (int i = 0; i < steps.Count; i++)
        {
            var row = new StepEventViewModel(i, steps[i]);
            row.Changed += OnRowChanged;
            Steps.Add(row);
        }

        loading = false;
    }

    private void OnRowChanged()
    {
        if (!loading)
        {
            Changed?.Invoke();
        }
    }
}
