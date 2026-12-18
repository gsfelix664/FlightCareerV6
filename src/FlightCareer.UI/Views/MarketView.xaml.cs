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

    public MarketView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateSellGridColumns(ActualWidth);
        SizeChanged += (_, e) => UpdateSellGridColumns(e.NewSize.Width);
    }

    private void UpdateSellGridColumns(double width)
    {
        if (width <= 0) return;
        SellGridColumns = width < 900 ? 1 : (width <= 1500 ? 2 : 3);
    }
}
