using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FileForge;

public sealed record FieldSpec(string Key, string Label, string DefaultValue = "", bool Password = false);

public static class Dialogs
{
    public static Dictionary<string, string>? Fields(Window owner, string title, string description, params FieldSpec[] specs)
    {
        var window = new Window
        {
            Owner = owner,
            Title = title,
            Width = 430,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.White,
            ShowInTaskbar = false
        };

        var root = new StackPanel { Margin = new Thickness(22) };
        root.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(32, 32, 32))
        });

        if (!string.IsNullOrWhiteSpace(description))
        {
            root.Children.Add(new TextBlock
            {
                Text = description,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 102, 102)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 7, 0, 16)
            });
        }

        var controls = new Dictionary<string, Control>();
        foreach (var spec in specs)
        {
            root.Children.Add(new TextBlock
            {
                Text = spec.Label,
                FontSize = 10,
                Foreground = new SolidColorBrush(Color.FromRgb(102, 102, 102)),
                Margin = new Thickness(0, 0, 0, 4)
            });

            Control input;
            if (spec.Password)
            {
                input = new PasswordBox
                {
                    Password = spec.DefaultValue,
                    Padding = new Thickness(8, 6),
                    Margin = new Thickness(0, 0, 0, 11)
                };
            }
            else
            {
                input = new TextBox
                {
                    Text = spec.DefaultValue,
                    Padding = new Thickness(8, 6),
                    Margin = new Thickness(0, 0, 0, 11)
                };
            }
            controls[spec.Key] = input;
            root.Children.Add(input);
        }

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };
        var cancel = new Button { Content = "Cancel", MinWidth = 78, Margin = new Thickness(0, 0, 7, 0), Padding = new Thickness(12, 7) };
        var ok = new Button
        {
            Content = "Continue",
            MinWidth = 90,
            Padding = new Thickness(12, 7),
            Background = new SolidColorBrush(Color.FromRgb(0, 103, 192)),
            Foreground = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0, 103, 192))
        };
        cancel.Click += (_, _) => { window.DialogResult = false; window.Close(); };
        ok.Click += (_, _) => { window.DialogResult = true; window.Close(); };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        window.Content = root;
        if (window.ShowDialog() != true)
            return null;

        var result = new Dictionary<string, string>();
        foreach (var (key, control) in controls)
        {
            result[key] = control switch
            {
                PasswordBox password => password.Password,
                TextBox text => text.Text,
                _ => ""
            };
        }
        return result;
    }

    public static string? Prompt(Window owner, string title, string label, string defaultValue = "", bool password = false)
    {
        var result = Fields(owner, title, "", new FieldSpec("value", label, defaultValue, password));
        return result is null ? null : result["value"];
    }
}
