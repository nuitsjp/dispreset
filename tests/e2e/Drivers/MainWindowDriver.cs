using System;
using Codeer.Friendly;
using Codeer.Friendly.Dynamic;
using Codeer.Friendly.Windows;
using Codeer.Friendly.Windows.Grasp;
using Codeer.TestAssistant.GeneratorToolKit;
using RM.Friendly.WPFStandardControls;
using DisPreset.E2eTests.Support;
using DisPreset.View;

namespace DisPreset.E2eTests.Drivers;

[WindowDriver(TypeFullName = "DisPreset.View.MainWindow")]
public sealed class MainWindowDriver : IAppVarOwner
{
    public WindowControl Core { get; }
    public AppVar AppVar => Core.AppVar;
    public WPFTextBlock Mode => new(AppVar.Dynamic().Template.FindName("ModeText", AppVar));

    public MainWindowDriver(WindowControl core) => Core = core;
    public MainWindowDriver(AppVar appVar) : this(new WindowControl(appVar)) { }

    public NoteListViewDriver NoteList => new(WaitForView(typeof(NoteListView)));
    public NoteEditViewDriver NoteEdit => new(WaitForView(typeof(NoteEditView)));
    public NoteDetailsViewDriver NoteDetails => new(WaitForView(typeof(NoteDetailsView)));

    private AppVar WaitForView(Type viewType)
    {
        AppVar? view = null;
        UiWait.Until(() =>
        {
            view = AppVar.VisualTree().ByType(viewType.FullName!).SingleOrDefault();
            return view != null;
        }, $"{viewType.Name} が表示されません。");
        return view!;
    }

    public ConfirmationDialogDriver WaitForConfirmation(Async operation)
        => new(Core.WaitForNextModal(operation));
}

public static class MainWindowDriverExtensions
{
    [WindowDriverIdentify(TypeFullName = "DisPreset.View.MainWindow")]
    public static MainWindowDriver AttachMainWindow(this WindowsAppFriend app)
        => new(app.WaitForIdentifyFromTypeFullName(typeof(MainWindow).FullName));
}
