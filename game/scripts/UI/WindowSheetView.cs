using System.Globalization;
using DealershipTycoon.Sim.Inventory;
using Godot;

namespace DealershipTycoon.Game.UI;

/// <summary>
/// Renders a realistic paper-styled dealership Lot Window Sheet (including 1985 FTC Buyers Guide disclosure)
/// and the reconstructed Original Factory Window Sticker (Monroney sheet, or aged/missing notice for junkers).
/// Designed to fit cleanly both inside the compact <see cref="CarCard"/> drawer and the wide <see cref="WikiWindow"/> article pane.
/// </summary>
public partial class WindowSheetView : VBoxContainer
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    // Authentic paper & ink palettes
    private static readonly Color PristinePaper = Color.FromHtml("#F5F1E4");
    private static readonly Color PristineBorder = Color.FromHtml("#252D38");
    private static readonly Color PristineHeader = Color.FromHtml("#1B2432");
    private static readonly Color PristineInk = Color.FromHtml("#171C24");
    private static readonly Color PristineMutedInk = Color.FromHtml("#4B5563");
    private static readonly Color PristineBoxBg = Color.FromHtml("#FFFFFF");

    private static readonly Color WeatheredPaper = Color.FromHtml("#E9DFC4");
    private static readonly Color WeatheredBorder = Color.FromHtml("#5C4D3A");
    private static readonly Color WeatheredHeader = Color.FromHtml("#423628");
    private static readonly Color WeatheredInk = Color.FromHtml("#261F17");
    private static readonly Color WeatheredMutedInk = Color.FromHtml("#5D5040");
    private static readonly Color WeatheredBoxBg = Color.FromHtml("#F2EAD5");

    private static readonly Color MissingBg = Color.FromHtml("#E0D8C5");
    private static readonly Color MissingStampRed = Color.FromHtml("#9B2C2C");

    private Button _lotTab = null!;
    private Button _originalTab = null!;
    private VBoxContainer _contentHost = null!;
    private DealershipSalesSheet? _sheet;
    private bool _showOriginal;
    private string _signature = string.Empty;

    public bool IsShowingOriginal => _showOriginal;

    public void Build()
    {
        if (_contentHost is not null) return;
        AddThemeConstantOverride("separation", 8);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var group = new ButtonGroup();
        _lotTab = UiTheme.Tab(new Button { Text = "Lot Window Sheet", ButtonGroup = group }, 10);
        _originalTab = UiTheme.Tab(new Button { Text = "Original Factory Sticker", ButtonGroup = group }, 10);
        _lotTab.Pressed += () => SetMode(showOriginal: false);
        _originalTab.Pressed += () => SetMode(showOriginal: true);
        AddChild(Ui.Row(6, _lotTab, _originalTab));

        _contentHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _contentHost.AddThemeConstantOverride("separation", 6);
        AddChild(_contentHost);
    }

    public void ShowSheet(DealershipSalesSheet sheet, bool preferOriginal = false, bool resetMode = true)
    {
        Build();
        _sheet = sheet;
        bool canShowLot = sheet.IsOwnedByStore && !sheet.IsServiceVehicle;
        _lotTab.Visible = canShowLot;
        _originalTab.Visible = true;

        if (resetMode)
        {
            _showOriginal = preferOriginal || !canShowLot;
        }
        else if (!canShowLot)
        {
            _showOriginal = true;
        }

        _lotTab.SetPressedNoSignal(!_showOriginal);
        _originalTab.SetPressedNoSignal(_showOriginal);

        string sig = BuildSignature(sheet, _showOriginal);
        if (sig == _signature) return;
        _signature = sig;
        RebuildSheet(sheet, _showOriginal);
    }

    public void SetMode(bool showOriginal)
    {
        if (_sheet is null) return;
        bool canShowLot = _sheet.IsOwnedByStore && !_sheet.IsServiceVehicle;
        bool target = showOriginal || !canShowLot;
        _showOriginal = target;
        _lotTab.SetPressedNoSignal(!target);
        _originalTab.SetPressedNoSignal(target);
        string sig = BuildSignature(_sheet, target);
        if (sig == _signature) return;
        _signature = sig;
        RebuildSheet(_sheet, target);
    }

    private void RebuildSheet(DealershipSalesSheet sheet, bool showOriginal)
    {
        foreach (var child in _contentHost.GetChildren())
        {
            _contentHost.RemoveChild(child);
            child.QueueFree();
        }

        if (showOriginal)
        {
            BuildOriginalView(sheet);
        }
        else
        {
            BuildLotSalesView(sheet);
        }
    }

    private void BuildLotSalesView(DealershipSalesSheet sheet)
    {
        var paper = CreatePaperPanel(PristinePaper, PristineBorder, out var body);

        // Store top banner
        var banner = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        banner.AddThemeStyleboxOverride("panel", FlatBox(PristineHeader, 12, 8, 2));
        string statusTag = sheet.IsFactoryNew ? "FACTORY NEW" : sheet.IsForSale ? "FOR SALE" : "OFF SALE";
        var bannerRow = Ui.Row(8,
            InkLabel(sheet.DealershipName.ToUpperInvariant(), Colors.White, 13, expand: true),
            InkLabel($"STK #{sheet.StockNumber} · {statusTag}", Color.FromHtml("#F6C453"), 12));
        banner.AddChild(bannerRow);
        body.AddChild(banner);

        // Vehicle title & prominent price block
        var headerBlock = Ui.Column(2,
            InkText(sheet.VehicleTitle.ToUpperInvariant(), PristineInk, 18),
            InkText($"{sheet.TrimName} · {sheet.BodyStyle}", PristineMutedInk, 12));
        headerBlock.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var priceTag = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var priceBox = FlatBox(Color.FromHtml("#1B2432"), 10, 6, 3);
        priceTag.AddThemeStyleboxOverride("panel", priceBox);
        priceTag.AddChild(Ui.Column(0,
            InkLabel("ASKING PRICE", Color.FromHtml("#CBD5E1"), 10),
            InkLabel(Money(sheet.AskingPrice), Color.FromHtml("#F6C453"), 20)));

        body.AddChild(Ui.Row(10, headerBlock, priceTag));
        body.AddChild(PaperRule(PristineBorder));

        // Paint swatch + key specs
        body.AddChild(PaintSwatchRow(sheet.PaintHex, $"{sheet.PaintName} Exterior", PristineInk));
        body.AddChild(InkGrid([
            ("VIN", sheet.Vin),
            ("Odometer", $"{sheet.DisplayedMileage:N0} mi" + (sheet.HasFiveDigitOdometer ? " (5-digit)" : "")),
            ("Title", sheet.TitleBrand),
            ("Prior Owners", sheet.IsFactoryNew ? "0 (New)" : sheet.PriorOwnerCount > 0 ? sheet.PriorOwnerCount.ToString(Culture) : "Unknown"),
            ("Engine", sheet.EngineSummary),
            ("Transmission", sheet.TransmissionSummary),
            ("Drivetrain", sheet.DrivetrainSummary),
        ], PristineInk, PristineMutedInk));

        body.AddChild(BuildEpaStrip(sheet.CityMpg, sheet.HighwayMpg, sheet.CombinedMpg, weathered: false));

        if (sheet.Highlights.Count > 0)
        {
            body.AddChild(InkLabel("VEHICLE HIGHLIGHTS & EQUIPMENT", PristineInk, 12));
            foreach (string h in sheet.Highlights)
            {
                body.AddChild(InkText($"•  {h}", PristineMutedInk, 12));
            }
        }

        // Authentic 1985 FTC Buyers Guide disclosure box
        var guidePanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var guideBox = FlatBox(PristineBoxBg, 10, 8, 2);
        guideBox.BorderColor = PristineInk;
        guideBox.SetBorderWidthAll(2);
        guidePanel.AddThemeStyleboxOverride("panel", guideBox);

        var guideCol = Ui.Column(4);
        if (sheet.IsFactoryNew)
        {
            guideCol.AddChild(InkLabel("MANUFACTURER NEW-VEHICLE WARRANTY", PristineInk, 13));
            guideCol.AddChild(InkText("Covered by the original factory new-vehicle limited warranty from date of first retail delivery.", PristineMutedInk, 12));
        }
        else
        {
            guideCol.AddChild(InkLabel("BUYERS GUIDE (1985 DEALER DISCLOSURE)", PristineInk, 13));
            guideCol.AddChild(InkText("IMPORTANT: Spoken promises are difficult to enforce. Ask the dealer to put all promises in writing.", PristineMutedInk, 11));
            guideCol.AddChild(PaperRule(PristineBorder));
            bool isWarranty = sheet.BuyersGuide == BuyersGuide.Warranty30;
            guideCol.AddChild(InkText(isWarranty ? "[   ]  AS IS - NO WARRANTY" : "[ X ]  AS IS - NO WARRANTY",
                isWarranty ? PristineMutedInk : PristineInk, isWarranty ? 12 : 13));
            guideCol.AddChild(InkText(isWarranty ? "[ X ]  DEALER WARRANTY — 30-DAY LIMITED REPAIR COVERAGE" : "[   ]  DEALER WARRANTY (OPTIONAL)",
                isWarranty ? Color.FromHtml("#166534") : PristineMutedInk, isWarranty ? 13 : 12));
            guideCol.AddChild(PaperRule(PristineBorder));
            guideCol.AddChild(InkLabel("DISCLOSED CONDITION / KNOWN ISSUES", PristineInk, 11));
            if (sheet.DisclosedIssues.Count > 0)
            {
                foreach (string issue in sheet.DisclosedIssues)
                {
                    guideCol.AddChild(InkText($"•  {issue}", Color.FromHtml("#9B2C2C"), 12));
                }
            }
            else
            {
                guideCol.AddChild(InkText("No known major mechanical defects disclosed on this form.", PristineMutedInk, 12));
            }
        }

        guidePanel.AddChild(guideCol);
        body.AddChild(guidePanel);

        if (sheet.HasUndisclosedKnownIssues)
        {
            body.AddChild(InkText("Dealer note: Known problems exist but are hidden (Keep quiet is active on this car).",
                Color.FromHtml("#9B2C2C"), 11));
        }

        _contentHost.AddChild(paper);
    }

    private void BuildOriginalView(DealershipSalesSheet sheet)
    {
        var st = sheet.OriginalSticker;
        if (st.State == OriginalStickerState.Missing)
        {
            var missingPanel = CreatePaperPanel(MissingBg, WeatheredBorder, out var mBody);
            var stamp = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            stamp.AddThemeStyleboxOverride("panel", FlatBox(MissingStampRed, 10, 6, 2));
            stamp.AddChild(InkLabel("ORIGINAL FACTORY WINDOW STICKER — MISSING", Colors.White, 13));
            mBody.AddChild(stamp);

            mBody.AddChild(InkText($"{st.ModelYear} {st.ManufacturerName} {st.ModelAndTrim}".ToUpperInvariant(), WeatheredInk, 16));
            mBody.AddChild(InkText(st.MissingReason, MissingStampRed, 13));
            mBody.AddChild(PaperRule(WeatheredBorder));
            mBody.AddChild(InkText(
                $"Factory records for this VIN ({st.Vin}) list an estimated original delivered MSRP of {Money(st.TotalOriginalMsrp)} when new in {st.ModelYear}.",
                WeatheredMutedInk, 12));

            if (sheet.IsOwnedByStore && !sheet.IsServiceVehicle)
            {
                var switchBtn = Ui.Button("View Current Lot Window Sheet", () => SetMode(showOriginal: false));
                mBody.AddChild(switchBtn);
            }

            _contentHost.AddChild(missingPanel);
            return;
        }

        bool weathered = st.State == OriginalStickerState.Weathered;
        Color paperBg = weathered ? WeatheredPaper : PristinePaper;
        Color border = weathered ? WeatheredBorder : PristineBorder;
        Color header = weathered ? WeatheredHeader : PristineHeader;
        Color ink = weathered ? WeatheredInk : PristineInk;
        Color mutedInk = weathered ? WeatheredMutedInk : PristineMutedInk;
        Color boxBg = weathered ? WeatheredBoxBg : PristineBoxBg;

        var paper = CreatePaperPanel(paperBg, border, out var body);

        var banner = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        banner.AddThemeStyleboxOverride("panel", FlatBox(header, 12, 8, 2));
        string stateBadge = weathered ? "PRESERVED GLOVEBOX COPY" : "ORIGINAL FACTORY STICKER";
        banner.AddChild(Ui.Row(8,
            InkLabel($"{st.ModelYear} {st.ManufacturerName.ToUpperInvariant()}", Colors.White, 14, expand: true),
            InkLabel(stateBadge, Color.FromHtml("#F6C453"), 11)));
        body.AddChild(banner);

        body.AddChild(InkText(st.ModelAndTrim.ToUpperInvariant(), ink, 18));
        body.AddChild(InkText($"{st.BodyStyle}  ·  {st.Origin}  ·  {st.AssemblyNote}", mutedInk, 12));
        body.AddChild(PaperRule(border));

        body.AddChild(PaintSwatchRow(st.PaintHex, $"{st.PaintName}  /  {st.InteriorTrim}", ink));
        body.AddChild(InkGrid([
            ("VIN", st.Vin),
            ("Engine", st.EngineSummary),
            ("Transmission", st.TransmissionSummary),
            ("Drivetrain", st.DrivetrainSummary),
            ("Curb Weight", $"{st.CurbWeightLbs:N0} lb"),
            ("0–60 mph", $"{st.ZeroToSixtySec:0.0} sec"),
        ], ink, mutedInk));

        body.AddChild(BuildEpaStrip(st.CityMpg, st.HighwayMpg, st.CombinedMpg, weathered));

        if (st.StandardEquipment.Count > 0)
        {
            body.AddChild(InkLabel("STANDARD FACTORY EQUIPMENT", ink, 12));
            foreach (string eq in st.StandardEquipment)
            {
                body.AddChild(InkText($"•  {eq}", mutedInk, 12));
            }
        }

        // Itemized MSRP Ledger Box
        var msrpPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var msrpBox = FlatBox(boxBg, 10, 8, 2);
        msrpBox.BorderColor = border;
        msrpBox.SetBorderWidthAll(2);
        msrpPanel.AddThemeStyleboxOverride("panel", msrpBox);

        var msrpCol = Ui.Column(3);
        msrpCol.AddChild(InkLabel("MANUFACTURER'S SUGGESTED RETAIL PRICE", ink, 12));
        msrpCol.AddChild(MsrpLine("Base Vehicle Price", Money(st.BaseMsrp), ink, bold: false));
        foreach (var opt in st.OptionalEquipment)
        {
            msrpCol.AddChild(MsrpLine($"  + {opt.Name}", Money(opt.Price), mutedInk, bold: false));
        }
        msrpCol.AddChild(MsrpLine("Destination & Delivery Charge", Money(st.DestinationCharge), mutedInk, bold: false));
        msrpCol.AddChild(PaperRule(border));
        msrpCol.AddChild(MsrpLine("TOTAL ORIGINAL MSRP", Money(st.TotalOriginalMsrp), ink, bold: true));
        msrpPanel.AddChild(msrpCol);
        body.AddChild(msrpPanel);

        body.AddChild(InkText($"Price as originally manufactured in {st.ModelYear}. Information provided pursuant to federal automobile disclosure standards.",
            mutedInk, 11));
        _contentHost.AddChild(paper);
    }

    private static PanelContainer CreatePaperPanel(Color paperColor, Color borderColor, out VBoxContainer body)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var style = FlatBox(paperColor, 14, 12, 4);
        style.BorderColor = borderColor;
        style.SetBorderWidthAll(2);
        panel.AddThemeStyleboxOverride("panel", style);
        body = Ui.Column(7);
        body.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panel.AddChild(body);
        return panel;
    }

    private static HBoxContainer BuildEpaStrip(int cityMpg, int hwyMpg, int combinedMpg, bool weathered)
    {
        Color bg = weathered ? WeatheredBoxBg : PristineBoxBg;
        Color border = weathered ? WeatheredBorder : PristineBorder;
        Color ink = weathered ? WeatheredInk : PristineInk;
        Color muted = weathered ? WeatheredMutedInk : PristineMutedInk;

        Control Card(string heading, string bigVal)
        {
            var p = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var box = FlatBox(bg, 8, 5, 2);
            box.BorderColor = border;
            box.SetBorderWidthAll(1);
            p.AddThemeStyleboxOverride("panel", box);
            var c = Ui.Column(0, InkLabel(heading, muted, 10), InkLabel(bigVal, ink, 16));
            p.AddChild(c);
            return p;
        }

        return Ui.Row(6,
            Card("EPA CITY MPG", cityMpg.ToString(Culture)),
            Card("EPA HIGHWAY MPG", hwyMpg.ToString(Culture)),
            Card("COMBINED EST.", $"{combinedMpg} mpg"));
    }

    private static Control PaintSwatchRow(string hex, string text, Color ink)
    {
        Color swatchColor = Color.HtmlIsValid(hex) ? Color.FromHtml(hex) : Colors.Gray;
        var swatch = new ColorRect { Color = swatchColor, CustomMinimumSize = new Vector2(18, 14), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var frame = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        var box = FlatBox(Colors.Transparent, 1, 1, 2);
        box.BorderColor = ink;
        box.SetBorderWidthAll(1);
        frame.AddThemeStyleboxOverride("panel", box);
        frame.AddChild(swatch);
        return Ui.Row(8, frame, InkText(text, ink, 13));
    }

    private static GridContainer InkGrid((string Key, string Value)[] pairs, Color ink, Color mutedInk)
    {
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 3);
        foreach (var (key, value) in pairs)
        {
            var k = InkLabel(key, mutedInk, 12);
            k.CustomMinimumSize = new Vector2(88, 0);
            var v = InkText(value, ink, 12);
            v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            grid.AddChild(k);
            grid.AddChild(v);
        }
        return grid;
    }

    private static HBoxContainer MsrpLine(string label, string amount, Color ink, bool bold)
    {
        int size = bold ? 15 : 12;
        var left = InkText(label, ink, size);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        var right = InkLabel(amount, ink, size);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        return Ui.Row(8, left, right);
    }

    private static Label InkLabel(string text, Color color, int size, bool expand = false)
    {
        var label = Ui.Label(text, color, size);
        if (expand) label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return label;
    }

    private static Label InkText(string text, Color color, int size)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private static HSeparator PaperRule(Color color)
    {
        var sep = new HSeparator();
        sep.AddThemeStyleboxOverride("separator", new StyleBoxLine { Color = color, Thickness = 1 });
        return sep;
    }

    private static StyleBoxFlat FlatBox(Color color, int padX, int padY, int radius)
    {
        var box = UiTheme.Box(color, padX, padY);
        box.SetCornerRadiusAll(radius);
        return box;
    }

    private static string Money(long value) => "$" + value.ToString("N0", Culture);

    private static string BuildSignature(DealershipSalesSheet s, bool original) =>
        $"{original}|{s.IsOwnedByStore}|{s.IsForSale}|{s.AskingPrice}|{s.BuyersGuide}|{s.DiscloseProblems}|{s.DisclosedIssues.Count}|{s.OriginalSticker.State}|{s.OriginalSticker.Vin}";
}

internal static class WindowSheetLabelExt
{
    public static Label WithFontSize(this Label label, int size)
    {
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }
}
