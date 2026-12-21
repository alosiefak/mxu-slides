using System.Windows;
using MxU.Slides.Windows.Views.ServiceBuilder;

namespace MxU.Slides.Windows.Views;

// The toolbar's Service builder button (Phase 19): opens the Service builder window.
public partial class MainWindow
{
    private void ServiceBuilder_Click(object sender, RoutedEventArgs e) => ServiceBuilderWindow.Open(this, model);
}
