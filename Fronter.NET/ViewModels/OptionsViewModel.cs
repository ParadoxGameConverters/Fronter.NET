using Fronter.Models.Configuration.Options;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Fronter.ViewModels;

internal sealed class OptionsViewModel(IEnumerable<Option> items) : ViewModelBase {
	public ObservableCollection<Option> Items { get; } = [with(items)];
}