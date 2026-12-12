using CommunityToolkit.Mvvm.ComponentModel;

namespace DisPreset.ViewModel;

public partial class NavigationState : ObservableObject
{
    [ObservableProperty]
    private PageViewModel? _currentPage;
}
