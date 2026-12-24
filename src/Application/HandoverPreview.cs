using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ITDeviceReporting.Core.Handover;
using ITDeviceReporting.Core.Models;
using ITDeviceReporting.Localization;
using ITDeviceReporting.Reporting.Handover;

namespace ITDeviceReporting.App;

/// <summary>
/// Draws a small paper-like picture of the standard handover form. It uses the same values and clauses as the Word
/// file, so what the technician sees is what will be printed. The paper stays white in dark mode on purpose.
/// </summary>
internal static class HandoverPreview
{
    private const double PageWidth = 794;
    private const double PageHeight = 1123;
    private const int MaxItemLines = 12;
    private static readonly SolidColorBrush Ink = Frozen(0x1A, 0x1A, 0x1A);
    private static readonly SolidColorBrush Navy = Frozen(0x1F, 0x3A, 0x5F);
    private static readonly SolidColorBrush Accent = Frozen(0x2B, 0x6C, 0xB0);
    private static readonly SolidColorBrush Label = Frozen(0x52, 0x64, 0x7A);
    private static readonly SolidColorBrush StripLabel = Frozen(0xC3, 0xD3, 0xE8);
    private static readonly SolidColorBrush Line = Frozen(0xCB, 0xD5, 0xE1);
    private static readonly SolidColorBrush Head = Frozen(0xE8, 0xEE, 0xF5);
    private static readonly SolidColorBrush CardFill = Frozen(0xF5, 0xF8, 0xFC);

    public static FrameworkElement Build(FullDeviceReport report, HandoverFormRequest request, HandoverBranding branding, string? customTerms, ILocalizer loc)
    {
        string T(string key) => loc.Get("handover.standard." + key);
        HandoverRecord record = HandoverRecordFactory.Create(report, request, loc);
        Dictionary<string, string> v = HandoverRecordFactory.BuildTagValues(record, report, loc);
        string V(string tag) => v.TryGetValue(tag, out string? s) ? s : string.Empty;
        HandoverFormType type = request.FormType;
        bool isReturn = HandoverFormRules.IsReturn(type);
        bool device = request.IncludeDetectedItems && !request.ExcludedDetectedItems.Contains(0);

        var body = new StackPanel { Margin = new Thickness(56, 45, 56, 30) };
        body.Children.Add(TitleRow(branding, V));

        // The real reference is assigned when the form is created.
        List<(string, string)> meta = [(T("formNo"), V(HandoverTemplateTags.FormNo)), (T("date"), V(HandoverTemplateTags.FormDate)), (T("reference"), "········")];
        if (V(HandoverTemplateTags.AssetTag).Length > 0) meta.Add((T("assetTag"), V(HandoverTemplateTags.AssetTag)));
        var strip = new UniformGrid { Rows = 1, Background = Navy, Margin = new Thickness(0, 9, 0, 9) };
        foreach ((string label, string value) in meta)
        {
            strip.Children.Add(Stack(new Thickness(11, 4, 11, 5), Text(label, 10, StripLabel), Text(value, 14, Brushes.White, bold: true)));
        }

        body.Children.Add(strip);

        List<(string, string)> recipientLines = [(T("recipientTitle"), V(HandoverTemplateTags.RecipientTitle)), (T("department"), V(HandoverTemplateTags.Department))];
        if (type == HandoverFormType.Temporary) recipientLines.Add((T("temporaryUntil"), V(HandoverTemplateTags.TemporaryUntil)));
        if (isReturn) recipientLines.Add((T("returnReason"), V(HandoverTemplateTags.ReturnReason)));
        List<(string, string)> technicianLines =
        [
            (T("recipientTitle"), V(HandoverTemplateTags.TechnicianTitle)), (T("organization"), V(HandoverTemplateTags.Organization)),
            (T("deliveryLocation"), V(HandoverTemplateTags.DeliveryLocation)),
        ];
        string recipient = V(HandoverTemplateTags.RecipientName);
        string technician = V(HandoverTemplateTags.TechnicianName);
        Border recipientCard = PartyCard(T(isReturn ? "sign.returnedBy" : "sign.receivedBy"), recipient, recipientLines);
        Border technicianCard = PartyCard(T(isReturn ? "sign.receivedBy" : "sign.deliveredBy"), technician, technicianLines);
        body.Children.Add(Columns(15, isReturn ? [recipientCard, technicianCard] : [technicianCard, recipientCard]));

        if (device)
        {
            body.Children.Add(Section(T("section.device")));
            var grid = new UniformGrid { Columns = 2 };
            grid.Children.Add(Underlined(Inline((V(HandoverTemplateTags.DeviceDescription), Ink, true), ("  ·  " + V(HandoverTemplateTags.DeviceType), Label, false))));
            grid.Children.Add(Underlined(Inline((T("serial") + "  ", Label, false), (V(HandoverTemplateTags.DeviceSerial), Ink, true))));
            foreach ((string key, string tag) in new[]
            {
                ("cpu", HandoverTemplateTags.DeviceCpu), ("ram", HandoverTemplateTags.DeviceRam),
                ("gpu", HandoverTemplateTags.DeviceGpu), ("storage", HandoverTemplateTags.DeviceStorage),
                ("os", HandoverTemplateTags.DeviceOs), ("deviceName", HandoverTemplateTags.DeviceName),
            })
            {
                grid.Children.Add(Underlined(Stack(default, Text(T(key), 10, Label), Text(V(tag), 12, Ink))));
            }

            body.Children.Add(grid);
        }

        body.Children.Add(Section(T(isReturn ? "section.itemsReturned" : type == HandoverFormType.ConditionReport ? "section.itemsChecked" : "section.items")));
        var items = HandoverRecordFactory.BuildItemRows(record, loc);
        bool condition = type == HandoverFormType.ConditionReport;
        List<string[]> rows = condition
            ? [[T("colNo"), T("colName"), T("colSerial"), T("colCondition"), T("colDamage"), T("colPhoto")]]
            : [[T("colNo"), T("colType"), T("colName"), T("colSerial"), T("colQty"), T("colCondition")]];
        foreach (var item in items.Take(MaxItemLines))
        {
            string I(string tag) => item.TryGetValue(tag, out string? s) ? s : string.Empty;
            rows.Add(condition
                ? [I(HandoverTemplateTags.ItemNo), I(HandoverTemplateTags.ItemDescription), I(HandoverTemplateTags.ItemSerial),
                    I(HandoverTemplateTags.ItemCondition), I(HandoverTemplateTags.ItemConditionNote), string.Empty]
                : [I(HandoverTemplateTags.ItemNo), I(HandoverTemplateTags.ItemType), I(HandoverTemplateTags.ItemDescription),
                    I(HandoverTemplateTags.ItemSerial), I(HandoverTemplateTags.ItemQuantity), I(HandoverTemplateTags.ItemCondition)]);
        }

        body.Children.Add(Table(rows, condition ? [37, 0, 113, 73, 170, 93] : [37, 113, 0, 136, 50, 83], condition ? [0, 3, 5] : [0, 4, 5]));
        if (items.Count > MaxItemLines) body.Children.Add(Text(loc.Format("handover.ui.previewMore", items.Count - MaxItemLines), 12, Label));
        TextBlock total = Text(loc.Format("handover.standard.total", items.Count), 11.5, Navy, bold: true);
        total.TextAlignment = TextAlignment.Right;
        total.Margin = new Thickness(0, 4, 0, 0);
        body.Children.Add(total);
        if (V(HandoverTemplateTags.Notes).Length > 0) body.Children.Add(Inline((T("notes") + ": ", Label, true), (V(HandoverTemplateTags.Notes), Ink, false)));

        body.Children.Add(Section(T(isReturn || condition ? "section.termsReturn" : "section.terms")));
        int n = 0;
        foreach (string clause in HandoverStandardForm.Terms(loc, type, customTerms))
        {
            n++;
            body.Children.Add(Labelled(n.ToString(CultureInfo.InvariantCulture) + ".", clause, 23, 12, Accent, boldLabel: true));
        }

        (string Role, string Name, string Title) first = (T(isReturn ? "sign.returnedBy" : "sign.deliveredBy"),
            isReturn ? recipient : technician, V(isReturn ? HandoverTemplateTags.RecipientTitle : HandoverTemplateTags.TechnicianTitle));
        (string Role, string Name, string Title) second = (T("sign.receivedBy"),
            isReturn ? technician : recipient, V(isReturn ? HandoverTemplateTags.TechnicianTitle : HandoverTemplateTags.RecipientTitle));
        Grid sign = Columns(11, new[] { first, second, (Role: T("sign.approvedBy"), Name: string.Empty, Title: string.Empty) }.Select(p => new Border
        {
            BorderBrush = Line,
            BorderThickness = new Thickness(1, 0, 1, 1),
            Child = Stack(default, new Border { Height = 3, Background = Navy }, Stack(new Thickness(9, 5, 9, 60),
                Text(p.Role, 11.5, Navy, bold: true),
                Labelled(T("sign.name"), p.Name, 63, 11.5, Label, boldValue: true),
                Labelled(T("sign.title"), p.Title, 63, 11.5, Label),
                Labelled(T("sign.date"), "..... / ..... / ..........", 63, 11.5, Label),
                Labelled(T("sign.signature"), string.Empty, 63, 11.5, Label))),
        }).ToArray());
        sign.Margin = new Thickness(0, 10, 0, 0);
        body.Children.Add(sign);

        var page = new Grid { Width = PageWidth, MinHeight = PageHeight, Background = Brushes.White };
        page.Children.Add(body);
        TextElementDefaults(page);
        return page;
    }

    private static Grid TitleRow(HandoverBranding branding, Func<string, string> v)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(286) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());

        ImageSource? logo = HandoverLogoProcessor.ToImage(branding.LogoPng);
        FrameworkElement brand = logo is not null
            ? new Image { Source = logo, MaxHeight = 72, MaxWidth = 242, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left }
            : Text(v(HandoverTemplateTags.Organization), 17, Navy, bold: true);
        brand.VerticalAlignment = VerticalAlignment.Center;
        TextBlock title = Text(v(HandoverTemplateTags.FormType), 25, Navy, bold: true);
        title.TextAlignment = TextAlignment.Right;
        StackPanel right = Stack(default, title);
        if (logo is not null)
        {
            TextBlock organization = Text(v(HandoverTemplateTags.Organization), 12.5, Label);
            organization.TextAlignment = TextAlignment.Right;
            right.Children.Add(organization);
        }

        right.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(right, 1);
        grid.Children.Add(brand);
        grid.Children.Add(right);
        return grid;
    }

    private static Border PartyCard(string role, string name, List<(string Label, string Value)> lines)
    {
        StackPanel content = Stack(new Thickness(11, 5, 11, 6), Text(role, 10, Accent, bold: true), Text(name, 16, Navy, bold: true));
        foreach ((string label, string value) in lines) content.Children.Add(Labelled(label, value, 86, 12, Label));
        return new Border { BorderBrush = Accent, BorderThickness = new Thickness(4, 0, 0, 0), Background = CardFill, Child = content };
    }

    /// <summary>Equal columns with a gap between them.</summary>
    private static Grid Columns(double gap, FrameworkElement[] cells)
    {
        var grid = new Grid();
        for (int i = 0; i < cells.Length; i++)
        {
            if (i > 0) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(cells[i], i * 2);
            grid.Children.Add(cells[i]);
        }

        return grid;
    }

    private static Border Underlined(UIElement child) => new()
    {
        BorderBrush = Line,
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(6, 2, 6, 3),
        Child = child,
    };

    private static Grid Labelled(string label, string value, double labelWidth, double size, Brush labelBrush, bool boldLabel = false, bool boldValue = false)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        TextBlock text = Text(value, size, Ink, boldValue);
        Grid.SetColumn(text, 1);
        grid.Children.Add(Text(label, size, labelBrush, boldLabel));
        grid.Children.Add(text);
        return grid;
    }

    private static StackPanel Stack(Thickness margin, params UIElement[] children)
    {
        var panel = new StackPanel { Margin = margin };
        foreach (UIElement child in children) panel.Children.Add(child);
        return panel;
    }

    private static TextBlock Inline(params (string Text, Brush Brush, bool Bold)[] runs)
    {
        var block = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap };
        foreach ((string text, Brush brush, bool bold) in runs)
        {
            block.Inlines.Add(new System.Windows.Documents.Run(text) { Foreground = brush, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
        }

        return block;
    }

    private static Grid Table(List<string[]> rows, double[] widths, int[] centered)
    {
        var grid = new Grid();
        foreach (double w in widths)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w > 0 ? new GridLength(w) : new GridLength(1, GridUnitType.Star) });
        }

        for (int r = 0; r < rows.Count; r++)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            bool edge = r == 0 || r == rows.Count - 1;
            for (int c = 0; c < widths.Length; c++)
            {
                var cell = new Border
                {
                    BorderBrush = edge ? Navy : Line,
                    BorderThickness = r == 0 ? new Thickness(0, 1.5, 0, 0) : new Thickness(0, 0, 0, edge ? 1.5 : 1),
                    Padding = new Thickness(5, 4, 5, 4),
                    Background = r == 0 ? Head : null,
                    Child = Text(rows[r][c], 11.5, r == 0 ? Navy : Ink, bold: r == 0, center: centered.Contains(c)),
                };
                Grid.SetRow(cell, r);
                Grid.SetColumn(cell, c);
                grid.Children.Add(cell);
            }
        }

        return grid;
    }

    private static TextBlock Section(string text)
    {
        TextBlock block = Text(text, 12.5, Navy, bold: true);
        block.Margin = new Thickness(0, 13, 0, 5);
        return block;
    }

    private static TextBlock Text(string text, double size, Brush brush, bool bold = false, bool center = false) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = brush,
        FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
    };

    private static void TextElementDefaults(DependencyObject page)
    {
        System.Windows.Documents.TextElement.SetFontFamily(page, new FontFamily("Calibri, Segoe UI"));
        TextOptions.SetTextFormattingMode(page, TextFormattingMode.Ideal); // scaled by a Viewbox
    }

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
