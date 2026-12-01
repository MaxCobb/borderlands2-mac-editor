using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Borderlands2.Application;
namespace Borderlands2.Mac;
public sealed class App : Avalonia.Application
{
    public override void Initialize(){RequestedThemeVariant=ThemeVariant.Default;Styles.Add(new FluentTheme());}
    public override void OnFrameworkInitializationCompleted()
    {
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window=new MainWindow(new EditSession(new EditorBackend(),new LocalDiagnosticLog(),Borderlands2.Infrastructure.LocalEquipmentCatalog.LoadDefault()));
            desktop.MainWindow=window;
            desktop.ShutdownRequested+=(_,e)=>{if(!window.AllowShutdown){e.Cancel=true;_=window.RequestQuitAsync();}};
        }
        base.OnFrameworkInitializationCompleted();
    }
}
