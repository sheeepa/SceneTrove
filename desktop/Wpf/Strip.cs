using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Shijing.Presentation;

namespace Shijing.Wpf;

// Keep the actual buttons while a virtual row is rebound. A nested ItemsControl
// would tear down the child presenters each time the ItemsSource array changes.
public sealed class Strip : UniformGrid
{
    public static readonly DependencyProperty CardsProperty = DependencyProperty.Register(
        nameof(Cards), typeof(object), typeof(Strip), new PropertyMetadata(null, OnCardsChanged));
    public object? Cards { get => GetValue(CardsProperty); set => SetValue(CardsProperty,value); }
    public DataTemplate? Template { get; set { field = value; Refresh(); } }
    public Strip() { Loaded += (_,_) => Refresh(); }
    static void OnCardsChanged(DependencyObject target, DependencyPropertyChangedEventArgs args) =>
        ((Strip)target).Refresh();

    void Refresh()
    {
        if (Template == null) return;
        var tiles = Cards as Tile[] ?? []; int length=tiles.Length;
        while (Children.Count < length) Children.Add(new ContentPresenter {ContentTemplate=Template});
        for (int i=0; i<Children.Count; ++i)
        {
            var cell = (ContentPresenter)Children[i];
            cell.Content = cell.DataContext = i < length ? tiles[i] : null;
            cell.Visibility = i < length ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
