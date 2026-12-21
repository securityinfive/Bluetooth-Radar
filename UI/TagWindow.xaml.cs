using System.Windows;
using BluetoothRadar.Core;

namespace BluetoothRadar.UI;

public partial class TagWindow : Window
{
    public DeviceTag Result { get; }
    public bool Removed { get; private set; }

    public TagWindow(DeviceViewModel device, DeviceTag working)
    {
        InitializeComponent();
        Result = working;
        Heading.Text = device.Tag is null ? "Tag this device" : "Edit tag";
        SubHeading.Text = $"{device.Kind} · {device.Maker} · {device.AddressText}";
        NameBox.Text = working.Name;
        NotesBox.Text = working.Notes;
        MineCheck.IsChecked = working.Trusted;
        WatchCheck.IsChecked = working.Watch;
        RemoveButton.IsEnabled = device.Tag != null;
        RotateNote.Visibility = DeviceRegistry.IsRotating(device.AddressKind) ? Visibility.Visible : Visibility.Collapsed;
        Loaded += (_, _) => { NameBox.Focus(); NameBox.SelectAll(); };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Result.Name = NameBox.Text.Trim();
        Result.Notes = NotesBox.Text.Trim();
        Result.Trusted = MineCheck.IsChecked == true;
        Result.Watch = WatchCheck.IsChecked == true;
        DialogResult = true;
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        Removed = true;
        DialogResult = true;
    }
}
