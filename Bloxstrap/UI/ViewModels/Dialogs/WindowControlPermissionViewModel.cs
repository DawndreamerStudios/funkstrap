using System.Windows.Input;
using Bloxstrap.Integrations;
using CommunityToolkit.Mvvm.Input;

namespace Bloxstrap.UI.ViewModels.Dialogs;

internal class WindowControlPermissionViewModel : NotifyPropertyChangedViewModel
{
    private readonly long universeId;

    public List<ActivityData>? GameHistory { get; private set; }

    public GenericTriState LoadState { get; private set; } = GenericTriState.Unknown;

    public string Error { get; private set; } = String.Empty;

    public ICommand CloseWindowCommand => new RelayCommand(RequestClose);
    
    public bool BlacklistFromAsking { get; set; } = false;
        
    public EventHandler? RequestCloseEvent;

    public WindowControlPermissionViewModel(long universeId)
    {
        this.universeId = universeId;
        LoadData();
    }

    private async void LoadData()
    {
        LoadState = GenericTriState.Unknown;
        OnPropertyChanged(nameof(LoadState));

        List<ActivityData> thingy = new();
        UniverseDetails? universe = UniverseDetails.LoadFromCache(universeId);
        if (universe == null)
            await UniverseDetails.FetchSingle(universeId);
        universe = UniverseDetails.LoadFromCache(universeId);

        ActivityData data = new ActivityData();
        data.UniverseDetails = universe;
        thingy.Add(data);

        GameHistory = new(thingy);

        OnPropertyChanged(nameof(GameHistory));

        LoadState = GenericTriState.Successful;
        OnPropertyChanged(nameof(LoadState));
    }

    private void RequestClose() => RequestCloseEvent?.Invoke(this, EventArgs.Empty);
}