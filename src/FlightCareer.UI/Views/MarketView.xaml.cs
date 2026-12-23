using System.Windows;
using System.Windows.Controls;

namespace FlightCareer.UI.Views;

public partial class MarketView : UserControl
{
    public static readonly DependencyProperty SellGridColumnsProperty =
        DependencyProperty.Register(
            nameof(SellGridColumns),
            typeof(int),
            typeof(MarketView),
            new PropertyMetadata(2));

    public int SellGridColumns
    {
        get => (int)GetValue(SellGridColumnsProperty);
        set => SetValue(SellGridColumnsProperty, value);
    }

    /// <summary>Largura insuficiente para texto e blocos lado a lado nos cabeçalhos.</summary>
    public static readonly DependencyProperty IsNarrowProperty =
        DependencyProperty.Register(
            nameof(IsNarrow),
            typeof(bool),
            typeof(MarketView),
            new PropertyMetadata(false));

    public bool IsNarrow
    {
        get => (bool)GetValue(IsNarrowProperty);
        set => SetValue(IsNarrowProperty, value);
    }

    public MarketView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateLayoutForWidth(ActualWidth);
        SizeChanged += (_, e) => UpdateLayoutForWidth(e.NewSize.Width);
    }

    private void UpdateLayoutForWidth(double width)
    {
        if (width <= 0) return;
        SellGridColumns = width < 900 ? 1 : (width <= 1500 ? 2 : 3);
        IsNarrow = width < 1000;
    }
}
