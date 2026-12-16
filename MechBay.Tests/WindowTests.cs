using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MechBay.Tests;

/// <summary> Rendert das echte WPF-Fenster ohne Spielzugriff, Benutzerprofil und sichtbare Fenster. </summary>
public sealed class WindowTests
{
    [Fact]
    public void RendersDemoInBothLanguages()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            var temp = Directory.CreateTempSubdirectory("mechbay-wpf-");
            try
            {
                var app = new App();
                app.InitializeComponent();
                var vm = new MainViewModel(temp.FullName);
                vm.Open(new Settings(Demo: true), false);
                var window = new MainWindow(vm);
                var visual = (FrameworkElement)window.Content;
                foreach (string language in new[] { "de", "en" })
                {
                    vm.SwitchLanguage(language);
                    int w = language == "de" ? 1140 : 920;
                    int h = language == "de" ? 770 : 620;
                    visual.Measure(new(w, h));
                    visual.Arrange(new Rect(0, 0, w, h));
                    visual.UpdateLayout();
                    Assert.Equal(14, window.ModList.Items.Count);
                    Assert.Equal("Update", vm.Selected?.Data.State);
                    var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                    target.Render(visual);
                    if (Environment.GetEnvironmentVariable("MECHBAY_PREVIEW") is { } preview)
                    {
                        var encoder = new PngBitmapEncoder();
                        encoder.Frames.Add(BitmapFrame.Create(target));
                        using var stream = File.Create(Path.Combine(preview, language + ".png"));
                        encoder.Save(stream);
                    }
                }
                window.Close();
                app.Shutdown();
            }
            catch (Exception ex) { error = ex; }
            finally { temp.Delete(true); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
        Assert.Null(error);
    }
}
