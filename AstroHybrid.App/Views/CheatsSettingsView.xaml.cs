using System.Windows.Controls;
using AstroHybrid.App.ViewModels;

namespace AstroHybrid.App.Views
{
    public partial class CheatsSettingsView : UserControl
    {
        public CheatsSettingsView()
        {
            InitializeComponent();
            if (MainWindowViewModel.Current != null)
            {
                DataContext = new CheatsSettingsViewModel(MainWindowViewModel.Current);
            }
        }
    }
}
