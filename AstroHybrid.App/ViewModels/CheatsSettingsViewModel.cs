using System;
using System.Collections.ObjectModel;
using System.Windows.Input;
using AstroHybrid.App.Models;

namespace AstroHybrid.App.ViewModels
{
    public sealed class CheatRowViewModel : ViewModelBase
    {
        private readonly CheatsSettingsViewModel _owner;
        private readonly Func<int> _read;
        private readonly Action<int> _write;

        public CheatRowViewModel(CheatsSettingsViewModel owner, CheatId id, Func<int> read, Action<int> write)
        {
            _owner = owner;
            _read = read;
            _write = write;
            var info = CheatCatalog.Get(id);
            Id = id;
            Label = info.Label;
            Help = info.Help;
            Labels = CheatCatalog.Labels(id);
        }

        public CheatId Id { get; }
        public string Label { get; }
        public string Help { get; }
        public string[] Labels { get; }

        public int SelectedIndex
        {
            get => CheatCatalog.IndexOf(Id, _read());
            set
            {
                if (value < 0) return;
                int next = CheatCatalog.ValueAt(Id, value);
                if (next == _read()) return;
                _write(next);
                OnPropertyChanged();
                OnPropertyChanged(nameof(ValueLabel));
                _owner.Commit();
            }
        }

        public string ValueLabel => CheatCatalog.Label(Id, _read());

        public bool IsAvailable => _owner.IsAvailable(Id);
        public string Status => IsAvailable ? "" : _owner.UnavailableReason;

        public void Refresh()
        {
            OnPropertyChanged(nameof(SelectedIndex));
            OnPropertyChanged(nameof(ValueLabel));
            OnPropertyChanged(nameof(IsAvailable));
            OnPropertyChanged(nameof(Status));
        }
    }

    public sealed class CheatsSettingsViewModel : ViewModelBase
    {
        private readonly MainWindowViewModel _mainViewModel;

        public CheatsSettingsViewModel(MainWindowViewModel mainViewModel)
        {
            _mainViewModel = mainViewModel;
            _mainViewModel.PropertyChanged += (sender, e) => OnPropertyChanged(string.Empty);
            Rows = new ObservableCollection<CheatRowViewModel>();
            foreach (var id in CheatCatalog.DisplayOrder)
            {
                Rows.Add(new CheatRowViewModel(this, id,
                    () => _mainViewModel.Settings.GetCheat(id),
                    value => _mainViewModel.Settings.SetCheat(id, value)));
            }
            ResetAllCommand = new RelayCommand(ResetAll);
        }

        public ObservableCollection<CheatRowViewModel> Rows { get; }
        public ICommand ResetAllCommand { get; }

        public string GameBuild
        {
            get
            {
                var title = _mainViewModel.Settings.GameTitleId;
                var version = _mainViewModel.Settings.GameVersion;
                return string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(version)
                    ? "The installed build is checked at launch."
                    : $"{title} {version}";
            }
        }

        public string UnavailableReason =>
            string.Equals(_mainViewModel.Settings.GameTitleId, "PPSA21564", StringComparison.OrdinalIgnoreCase)
                ? "Not verified for this game version. Update to PPSA21567 01.019.000."
                : "Not available in this build.";

        public bool IsAvailable(CheatId id)
        {
            var title = _mainViewModel.Settings.GameTitleId;
            var version = _mainViewModel.Settings.GameVersion;
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(version)) return true;
            return CheatCatalog.IsSupported(id, title, version);
        }

        public bool AnyUnavailable
        {
            get
            {
                foreach (var row in Rows)
                {
                    if (!row.IsAvailable) return true;
                }
                return false;
            }
        }

        public void Commit()
        {
            _mainViewModel.OnPropertyChanged(nameof(MainWindowViewModel.Settings));
        }

        private void ResetAll()
        {
            foreach (var info in CheatCatalog.All) _mainViewModel.Settings.SetCheat(info.Id, CheatCatalog.OffValue(info.Id));
            foreach (var row in Rows) row.Refresh();
            Commit();
        }
    }
}
