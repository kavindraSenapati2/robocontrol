using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;

namespace RoboControl.App.Behaviors;

/// <summary>
/// Attached property enabling automatic scroll-to-bottom on ListBox items without code-behind logic.
/// </summary>
public static class AutoScrollBehavior
{
    public static readonly DependencyProperty EnabledProperty =
        DependencyProperty.RegisterAttached(
            "Enabled",
            typeof(bool),
            typeof(AutoScrollBehavior),
            new PropertyMetadata(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject obj) => (bool)obj.GetValue(EnabledProperty);

    public static void SetEnabled(DependencyObject obj, bool value) => obj.SetValue(EnabledProperty, value);

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ListBox listBox)
            return;

        if ((bool)e.NewValue)
        {
            if (listBox.Items is INotifyCollectionChanged incc)
                incc.CollectionChanged += (_, _) => ScrollToEnd(listBox);
        }
    }

    private static void ScrollToEnd(ListBox listBox)
    {
        if (listBox.Items.Count > 0 && GetEnabled(listBox))
            listBox.ScrollIntoView(listBox.Items[^1]);
    }
}
