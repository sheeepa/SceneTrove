using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shijing.Wpf;

// The text remains the button's accessible content when a small toolbar shows only the symbol.
public sealed class StudioButton : Button
{
    public static readonly DependencyProperty SymbolProperty =
        DependencyProperty.Register(nameof(Symbol),typeof(Geometry),typeof(StudioButton));
    public static readonly DependencyProperty BadgeProperty =
        DependencyProperty.Register(nameof(Badge),typeof(string),typeof(StudioButton));
    public static readonly DependencyProperty ActiveProperty =
        DependencyProperty.Register(nameof(Active),typeof(bool),typeof(StudioButton));
    public static readonly DependencyProperty IconOnlyProperty =
        DependencyProperty.Register(nameof(IconOnly),typeof(bool),typeof(StudioButton));
    public Geometry? Symbol {get=>(Geometry?)GetValue(SymbolProperty);set=>SetValue(SymbolProperty,value);}
    public string? Badge {get=>(string?)GetValue(BadgeProperty);set=>SetValue(BadgeProperty,value);}
    public bool Active {get=>(bool)GetValue(ActiveProperty);set=>SetValue(ActiveProperty,value);}
    public bool IconOnly {get=>(bool)GetValue(IconOnlyProperty);set=>SetValue(IconOnlyProperty,value);}
}
