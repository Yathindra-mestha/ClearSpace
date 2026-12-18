using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace ClearSpace;

public partial class SchedulePanel : UserControl
{
    internal SchedulePanel(Options options)
    {
        InitializeComponent();
        Frequency.ItemsSource = new[] { "Off", "Daily", "Weekly" };
        Day.ItemsSource = CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames;
        Day.SelectedIndex = options.Day;
        Time.Text = options.Time;
        Prefetch.IsChecked = options.Prefetch;
        Frequency.SelectionChanged += (_, _) =>
        {
            Weekly.Visibility = Frequency.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
            Clock.Visibility = Notice.Visibility = Frequency.SelectedIndex > 0 ? Visibility.Visible : Visibility.Collapsed;
            Error.Visibility = Visibility.Collapsed;
        };
        Frequency.SelectedIndex = options.Frequency;
    }
}
