using ApriP7M.App.Services;
using ApriP7M.Core.Signatures;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace ApriP7M.App.Views;

/// <summary>"Dettagli della firma": un blocco per firma, con etichette in parole semplici.</summary>
public static class SignatureDetailsDialog
{
    private const double NarrowWidth = 460;

    public static async Task ShowAsync(
        XamlRoot xamlRoot, IReadOnlyList<SignatureInfo> signatures, IReadOnlyList<TimestampInfo> timestamps)
    {
        var rows = new List<Grid>();
        var root = new StackPanel { Spacing = 18 };

        foreach (var block in SignatureSummary.Details(signatures, timestamps))
        {
            var panel = new StackPanel { Spacing = 8 };
            var heading = new TextBlock
            {
                Text = block.Title,
                Style = (Style)Application.Current.Resources["CardHeadingStyle"]
            };
            AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
            panel.Children.Add(heading);

            foreach (var line in block.Lines)
            {
                var row = new Grid { ColumnSpacing = 16, RowSpacing = 0 };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

                // Colori dagli stili (ThemeResource), non da Application.Current.Resources:
                // il dialogo segue il tema dell'app, che può essere diverso da quello di Windows.
                var label = new TextBlock
                {
                    Text = line.Label,
                    Style = (Style)Application.Current.Resources["SecondaryTextStyle"]
                };
                var value = BuildValue(line);
                Grid.SetColumn(value, 1);
                row.Children.Add(label);
                row.Children.Add(value);
                rows.Add(row);
                panel.Children.Add(row);
            }

            root.Children.Add(panel);
        }

        root.Children.Add(new TextBlock
        {
            Text = SignatureSummary.DisclaimerLong,
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"]
        });

        var scroller = new ScrollViewer
        {
            Content = root,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            HorizontalScrollMode = ScrollMode.Disabled,
            MaxHeight = 480
        };

        // Etichetta sopra il valore se il riquadro è stretto o il testo è grande.
        bool? narrow = null;
        scroller.SizeChanged += (_, _) =>
        {
            var isNarrow = scroller.ActualWidth > 0 && scroller.ActualWidth < NarrowWidth;
            if (narrow == isNarrow)
            {
                return;
            }

            narrow = isNarrow;
            foreach (var row in rows)
            {
                row.ColumnDefinitions[0].Width = isNarrow ? new GridLength(0) : new GridLength(220);
                row.ColumnSpacing = isNarrow ? 0 : 16;
                var label = (FrameworkElement)row.Children[0];
                var value = (FrameworkElement)row.Children[1];
                Grid.SetRow(label, 0);
                Grid.SetColumn(label, 0);
                Grid.SetColumnSpan(label, isNarrow ? 2 : 1);
                Grid.SetRow(value, isNarrow ? 1 : 0);
                Grid.SetColumn(value, isNarrow ? 0 : 1);
                Grid.SetColumnSpan(value, isNarrow ? 2 : 1);
            }
        };

        var dialog = new ContentDialog
        {
            XamlRoot = xamlRoot,
            Title = "Dettagli della firma",
            Content = scroller,
            CloseButtonText = "Chiudi",
            DefaultButton = ContentDialogButton.Close
        };

        // Il dialogo sta fuori dalla pagina e prenderebbe il tema di Windows:
        // con l'app in chiaro e Windows in scuro si apriva nero.
        await dialog.FollowAppTheme().ShowAsync();
    }

    /// <summary>
    /// Il valore in grassetto, con davanti il segno che dice com'è (spunta verde,
    /// X rossa, "i") e sotto l'eventuale nota in parole semplici.
    /// </summary>
    private static FrameworkElement BuildValue(DetailLine line)
    {
        var text = new TextBlock
        {
            Text = line.Value,
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            Style = (Style)Application.Current.Resources["StrongTextStyle"]
        };

        var iconStyle = line.Mark switch
        {
            DetailMark.Ok => "MarkOkIconStyle",
            DetailMark.Error => "MarkErrorIconStyle",
            DetailMark.Info => "MarkInfoIconStyle",
            _ => null
        };

        FrameworkElement valueRow = text;
        if (iconStyle is not null)
        {
            var icon = new FontIcon
            {
                Style = (Style)Application.Current.Resources[iconStyle],
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 2, 0, 0)
            };
            // Il valore scritto ("Sì", "No") dice già tutto all'Assistente vocale.
            AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);

            var grid = new Grid { ColumnSpacing = 8 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(text, 1);
            grid.Children.Add(icon);
            grid.Children.Add(text);
            valueRow = grid;
        }

        if (string.IsNullOrWhiteSpace(line.Note))
        {
            return valueRow;
        }

        var panel = new StackPanel { Spacing = 2 };
        panel.Children.Add(valueRow);
        panel.Children.Add(new TextBlock
        {
            Text = line.Note,
            Style = (Style)Application.Current.Resources["SecondaryTextStyle"]
        });
        return panel;
    }
}
