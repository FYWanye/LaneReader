using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Globalization;
using System.Reflection;
using System.Windows.Forms;
using LaneReader;

internal static class LayoutTests
{
    private static int failures;

    [STAThread]
    private static int Main()
    {
        Run("Content does not overlap navigation", ContentDoesNotOverlapNavigation);
        Run("Appearance is the first navigation item", AppearanceIsFirstNavigationItem);
        Run("Every settings page has its own title", NavigationUpdatesPageTitle);
        Run("All boolean settings use modern switches", BooleanSettingsUseModernSwitches);
        Run("Numeric settings support editing and readback", NumericSettingsSupportEditingAndReadback);
        Run("Header master switch controls child switches", HeaderMasterControlsChildSwitches);
        Run("Data source options expose all three modes", DataSourceOptionsExposeAllModes);
        Run("About page contains required credits", AboutPageContainsRequiredCredits);
        Run("No global hotkey hints remain in the settings UI", NoGlobalHotkeyHintsRemain);
        Run("Cancel keeps original settings and apply copies edits", CancelKeepsOriginalAndApplyCopiesEdits);
        Run("Defaults use the built-in blue-white skin", DefaultsUseBuiltInSkin);
        Run("Default notes use blue left hand and white right hand", DefaultNotesUseBlueWhiteHands);
        Run("Notes are dropped only once fully below the clip edge", NoteDisappearsAtJudgeLine);
        Run("A half-passed note keeps falling under the key plane", NoteStaysVisibleUntilFullyBelowJudgeLine);
        Run("The smoothed song clock ignores publish jitter", SmoothedClockIgnoresPublishJitter);
        Run("A note above the judge line is drawn and nothing leaks below the key plane", NoteIsClippedAtJudgeLine);
        Run("A note that left the key plane leaves no pixels behind", NotePastJudgeLineDrawsNothing);
        Run("Holds render an opaque head followed by a translucent body", HoldsRenderOpaqueHeadThenTranslucentBody);
        Run("A hold head is dropped once it crosses the judge line", HoldHeadDropsAtJudgeLine);
        Run("Scroll speed works without an external skin or skin sync", ScrollSpeedWorksWithoutSkinPrerequisites);
        Run("Long charts scan only the visible note window", VisibleNoteRangeSkipsDistantNotes);
        Run("Visible range keeps long holds and their bodies", VisibleRangeKeepsLongHolds);
        Run("A busy live snapshot never blocks the render tick", BusySnapshotReadDoesNotBlock);
        Run("A busy snapshot keeps the live chart connected", BusySnapshotKeepsLiveChartConnected);
        Run("Built-in note blocks have rounded corners", BuiltInBlocksHaveRoundedCorners);
        Run("Plan header stays above the playfield", PlanHeaderStaysAbovePlayfield);
        Run("Appearance exposes the FPS monitor switch", AppearanceExposesFpsSwitch);
        Run("Appearance edits window height and note height", AppearanceEditsWindowHeightAndNoteHeight);
        Run("Main appearance controls use numeric fields", MainAppearanceControlsUseNumericFields);
        Run("Legacy key height stays at the default", LegacyKeyHeightStaysDefault);
        Run("Note height controls rendered note objects", NoteHeightControlsRenderedNotes);
        Run("FPS capsule uses a stable opaque background", FpsCapsuleUsesOpaqueBackground);
        Run("FPS monitor exposes tail frame time", FpsMonitorExposesTailFrameTime);
        Run("Dynamic text uses grayscale SourceOver compositing", DynamicTextUsesGrayscaleSourceOver);
        Run("Switching sections disposes the previous cards", SwitchingSectionsDisposesPreviousCards);
        Run("Every settings page avoids horizontal overflow", EverySettingsSectionFitsItsCards);
        Run("Slider drags clamp at both ends and stay inside the card", SliderDragClampsAtBothEnds);
        Run("Numeric editors are clean rounded text fields", NumericEditorsUseCleanRoundedTextFields);
        Run("Numeric editors accept typing and clamp on leave", NumericEditorsAcceptTypingAndClamp);
        Run("Skin section exposes archive and PNG import", SkinSectionExposesFileImport);
        Run("Skin section can restore the built-in skin", SkinSectionCanRestoreBuiltIn);
        Run("Inner roll checkbox selects inner-roll behavior", InnerRollCheckboxMapsToInnerRoll);
        Run("Planner summary names inner roll", PlannerSummaryNamesInnerRoll);
        Run("Opening settings preserves hidden appearance settings", OpeningSettingsPreservesHiddenAppearance);
        Run("Unwritable settings fall back to the portable file", UnwritableSettingsFallBackToPortableFile);
        Run("Chart titles have rich-text markup stripped", TitlesAreCleanedBeforeDisplay);
        Run("Garbled lane labels fall back to DFJK", GarbledLaneLabelsFallBackToDefault);
        Run("Saved oversized window is clamped into the screen", OversizedWindowIsClampedToScreen);
        Run("Animation curves start, end and overshoot as specified", AnimationCurvesMatchSpec);
        Run("Animations use the shared pump and settle on exact values", AnimationsUseSharedPumpAndSettle);
        Run("Button press springs with bounded overshoot and cancels", ButtonPressSpringsAndCancels);
        Run("Page switch fades one snapshot and ends clean", PageSwitchUsesSnapshotFadeAndEndsClean);
        Run("Text-heavy pages use opaque labels and shared cached resources", TextHeavyPagesUseOpaqueLabelsAndSharedResources);
        Console.WriteLine(failures == 0 ? "PASS" : "FAIL: " + failures);
        return failures == 0 ? 0 : 1;
    }

    private static IEnumerable<Control> DescendantsAndSelf(Control root)
    {
        if (root == null) yield break;
        yield return root;
        foreach (Control child in root.Controls)
            foreach (Control descendant in DescendantsAndSelf(child))
                yield return descendant;
    }

    private static T FindTagged<T>(Control root, string tag) where T : Control
    {
        foreach (Control control in DescendantsAndSelf(root))
        {
            T match = control as T;
            if (match != null && string.Equals(Convert.ToString(match.Tag, CultureInfo.InvariantCulture),
                tag, StringComparison.OrdinalIgnoreCase)) return match;
        }
        return null;
    }

    private static Button FindButton(Control root, string text)
    {
        foreach (Control control in DescendantsAndSelf(root))
        {
            Button button = control as Button;
            if (button != null && button.Text == text) return button;
        }
        return null;
    }

    private static Panel FindSettingsContent(SettingsForm form)
    {
        foreach (Control control in DescendantsAndSelf(form))
        {
            Panel panel = control as Panel;
            if (panel != null && "settingsContent".Equals(Convert.ToString(panel.Tag, CultureInfo.InvariantCulture))) return panel;
        }
        return null;
    }

    private static List<Button> FindNavigation(SettingsForm form)
    {
        var buttons = new List<Button>();
        string[] expected = { "外观", "皮肤", "排键", "数据源", "关于" };
        foreach (string title in expected)
        {
            Button button = FindButton(form, title);
            Assert(button != null, "navigation button was not found: " + title);
            buttons.Add(button);
        }
        return buttons;
    }

    private static void ShowSettingsPage(SettingsForm form, int index)
    {
        List<Button> navigation = FindNavigation(form);
        Assert(index >= 0 && index < navigation.Count, "invalid settings page " + index);
        navigation[index].PerformClick();
        Application.DoEvents();
        SettlePageTransition(form);
        form.PerformLayout();
    }

    // The 180ms page fade hides the content host while its snapshot fades, so controls inside
    // the new page cannot be clicked mid-fade. Tests click them immediately, so settle the
    // transition first, exactly as a click on the content area would in the running app.
    private static void SettlePageTransition(SettingsForm form)
    {
        FieldInfo cardField = typeof(SettingsForm).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic);
        object card = cardField == null ? null : cardField.GetValue(form);
        if (card == null) return;
        MethodInfo cancel = card.GetType().GetMethod("CancelPageTransition",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (cancel == null) return;
        cancel.Invoke(card, null);
        Application.DoEvents();
    }

    private static SettingsForm ShowSettingsForm(OverlaySettings settings)
    {
        SettingsForm form = new SettingsForm(settings);
        form.ShowInTaskbar = false;
        form.Location = new System.Drawing.Point(-32000, -32000);
        form.Show();
        Application.DoEvents();
        form.PerformLayout();
        return form;
    }

    private static void ContentDoesNotOverlapNavigation()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            Panel navigation = null;
            Panel content = FindSettingsContent(form);
            foreach (Control control in DescendantsAndSelf(form))
            {
                Panel panel = control as Panel;
                if (panel != null && !panel.AutoScroll && ContainsButtonText(panel, "外观"))
                    navigation = panel;
            }

            Assert(navigation != null, "navigation panel was not found");
            Assert(content != null, "content panel was not found");
            Rectangle navBounds = navigation.RectangleToScreen(navigation.ClientRectangle);
            Rectangle contentBounds = content.RectangleToScreen(content.ClientRectangle);
            Assert(contentBounds.Left >= navBounds.Right,
                "content overlaps navigation: content.left=" + contentBounds.Left +
                ", navigation.right=" + navBounds.Right);
            Assert(contentBounds.Right <= form.RectangleToScreen(form.ClientRectangle).Right,
                "content extends beyond form: content.right=" + contentBounds.Right);
        }
    }

    private static void AppearanceIsFirstNavigationItem()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            Button first = null;
            foreach (Control control in DescendantsAndSelf(form))
            {
                Button button = control as Button;
                if (button == null || FindNavigation(form).IndexOf(button) < 0) continue;
                Point location = button.RectangleToScreen(button.ClientRectangle).Location;
                if (first == null || location.Y < first.RectangleToScreen(first.ClientRectangle).Y)
                    first = button;
            }
            Assert(first != null, "navigation button was not found");
            Assert(first.Text == "外观",
                "first navigation item was \"" + first.Text + "\", expected \"外观\"");
        }
    }

    private static void NavigationUpdatesPageTitle()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            Label title = FindTagged<Label>(form, "pageTitle");
            Assert(title != null, "page title must be a Label tagged pageTitle");
            string[] expected = { "外观", "皮肤", "排键", "数据源", "关于" };
            for (int i = 0; i < expected.Length; i++)
            {
                ShowSettingsPage(form, i);
                Assert(title.Text == expected[i],
                    "page " + i + " title was \"" + title.Text + "\", expected \"" + expected[i] + "\"");
            }
        }
    }

    private static void BooleanSettingsUseModernSwitches()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            string[][] pages =
            {
                new[] { "clickThrough", "showFps", "showLabels", "showTitle", "showStatus", "showPlan", "showBarLines" },
                new[] { "useSkin", "noteImages", "showStage", "skinSync" },
                new[] { "outerRoll" }
            };
            for (int page = 0; page < pages.Length; page++)
            {
                ShowSettingsPage(form, page);
                foreach (string tag in pages[page])
                {
                    ModernCheckBox toggle = FindTagged<ModernCheckBox>(form, tag);
                    Assert(toggle != null, "boolean setting is not a ModernCheckBox: " + tag);
                    bool before = toggle.Checked;
                    toggle.Checked = !before;
                    Assert(toggle.Checked == !before, "modern switch did not accept a value: " + tag);
                }
            }
        }
    }

    private static void NumericSettingsSupportEditingAndReadback()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            string[] tags = { "width", "height", "noteHeight", "targetFps", "opacity", "approach" };
            foreach (string tag in tags) AssertNumericReadWrite(form, tag);
            ShowSettingsPage(form, 2);
            foreach (string tag in new[] { "resetMs", "rollWindow", "mergeMs" })
                AssertNumericReadWrite(form, tag);
        }
    }

    private static void AssertNumericReadWrite(SettingsForm form, string tag)
    {
        DarkNumericUpDown editor = FindTagged<DarkNumericUpDown>(form, tag);
        Assert(editor != null, "numeric setting is not a DarkNumericUpDown: " + tag);
        decimal next = editor.Value == editor.Minimum ? editor.Minimum + editor.Increment : editor.Value - editor.Increment;
        next = Math.Max(editor.Minimum, Math.Min(editor.Maximum, next));
        editor.Value = next;
        Assert(editor.Value == next, "numeric editor did not retain its value: " + tag);
        decimal readback = editor.Value;
        Assert(readback == next, "numeric editor did not read back its value: " + tag);
    }

    private static void HeaderMasterControlsChildSwitches()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ModernCheckBox master = FindTagged<ModernCheckBox>(form, "showLabels");
            Assert(master != null, "top information bar master switch was not found");
            foreach (bool enabled in new[] { false, true, false })
            {
                master.Checked = enabled;
                Application.DoEvents();
                foreach (string tag in new[] { "showTitle", "showStatus", "showPlan" })
                {
                    Control child = FindTagged<Control>(form, tag);
                    Assert(child != null, "child switch was not found: " + tag);
                    Assert(child.Enabled == enabled,
                        "master showLabels=" + enabled + " did not set Enabled on " + tag);
                }
            }
        }
    }

    private static void DataSourceOptionsExposeAllModes()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 3);
            ModernComboBox source = FindTagged<ModernComboBox>(form, "source");
            Assert(source != null, "data source selector was not found");
            Assert(source.ItemCount == 3, "data source option count was " + source.ItemCount);
            string[] expected = { "自动（优先游戏内存）", "仅游戏内存", "仅磁盘谱面" };
            string[] values = { "auto", "live", "disk" };
            for (int i = 0; i < expected.Length; i++)
            {
                source.SelectedIndex = i;
                Assert(source.SelectedText == expected[i],
                    "data source option " + i + " was \"" + source.SelectedText + "\"");
                OverlaySettings applied = ReadSettingsSnapshot(form);
                Assert(applied.Source == values[i], "data source readback was " + applied.Source);
            }
        }
    }

    private static void AboutPageContainsRequiredCredits()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 4);
            string allText = "";
            foreach (Control control in DescendantsAndSelf(form))
                allText += control.Text + "\n";
            string[] required =
            {
                "LaneReader", "v1.2.0", "FY_Wanye", "MIT",
                "https://github.com/FYWanye/LaneReader", "致谢", "主要功能"
            };
            foreach (string needle in required)
                Assert(allText.Contains(needle), "about page is missing \"" + needle + "\"");
        }
    }

    private static void NoGlobalHotkeyHintsRemain()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            string allText = "";
            for (int page = 0; page < 5; page++)
            {
                ShowSettingsPage(form, page);
                foreach (Control control in DescendantsAndSelf(form))
                    allText += control.Text + "\n";
            }
            for (int i = 1; i <= 8; i++)
                Assert(!allText.Contains("F" + i + " "), "settings UI still hints at hotkey F" + i);
            Assert(!allText.Contains("Ctrl+Alt"), "settings UI still hints at Ctrl+Alt arrows");
            Assert(!allText.Contains("快捷键"), "settings UI still mentions hotkeys");
            Assert(!allText.Contains("ShortcutRow"),
                "settings UI still uses the shortcut row control");
        }
    }

    private static void CancelKeepsOriginalAndApplyCopiesEdits()
    {
        OverlaySettings original = new OverlaySettings();
        original.W = 481;
        original.ShowFps = false;
        using (SettingsForm form = ShowSettingsForm(original))
        {
            DarkNumericUpDown width = FindTagged<DarkNumericUpDown>(form, "width");
            ModernCheckBox fps = FindTagged<ModernCheckBox>(form, "showFps");
            Assert(width != null && fps != null, "cancel test controls were not found");
            width.Value = 777;
            fps.Checked = true;
            Button cancel = FindButton(form, "取消");
            Assert(cancel != null, "cancel button was not found");
            cancel.PerformClick();
            Assert(original.W == 481 && !original.ShowFps, "cancel modified the original settings");
        }
        using (SettingsForm form = ShowSettingsForm(original))
        {
            DarkNumericUpDown width = FindTagged<DarkNumericUpDown>(form, "width");
            ModernCheckBox fps = FindTagged<ModernCheckBox>(form, "showFps");
            width.Value = 778;
            fps.Checked = true;
            Button apply = FindButton(form, "应用");
            Assert(apply != null, "apply button was not found");
            apply.PerformClick();
            Assert(original.W == 778 && original.ShowFps, "apply did not copy edits to the target");
        }
    }

    private static void DefaultsUseBuiltInSkin()
    {
        OverlaySettings settings = new OverlaySettings();
        Assert(!settings.UseSkin, "new settings still auto-load an external osu! skin");
    }

    private static void BuiltInBlocksHaveRoundedCorners()
    {
        MethodInfo makeBlock = typeof(OverlayForm).GetMethod(
            "MakeBlock", BindingFlags.Static | BindingFlags.NonPublic);
        Assert(makeBlock != null, "block renderer was not found");
        using (Bitmap bitmap = (Bitmap)makeBlock.Invoke(null,
            new object[] { 80, 24, System.Drawing.Color.FromArgb(80, 160, 255) }))
        {
            Assert(bitmap.GetPixel(1, 1).A < 64,
                "top-left corner is still square, alpha=" + bitmap.GetPixel(1, 1).A);
            Assert(bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2).A > 200,
                "block center is unexpectedly transparent");
        }
    }

    private static void DefaultNotesUseBlueWhiteHands()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "default_note_colors_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            OverlaySettings settings = new OverlaySettings();
            settings.Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                typeof(OverlayForm).GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                typeof(OverlayForm).GetMethod("RebuildStaticLayer", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                Bitmap[] notes = (Bitmap[])typeof(OverlayForm)
                    .GetField("cNotes", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay);
                Assert(notes[0] != null && notes[1] != null && notes[2] != null && notes[3] != null,
                    "default note bitmaps were not created");
                Color[] centers = new Color[4];
                for (int i = 0; i < 4; i++)
                    centers[i] = notes[i].GetPixel(notes[i].Width / 2, notes[i].Height / 2);
                Assert(IsBlue(centers[0]) && IsBlue(centers[1]),
                    "left hand was not blue: D=" + centers[0] + " F=" + centers[1]);
                Assert(IsWhite(centers[2]) && IsWhite(centers[3]),
                    "right hand was not white: J=" + centers[2] + " K=" + centers[3]);
                float aspect = notes[0].Width / (float)notes[0].Height;
                Assert(Math.Abs(aspect - 256f / 122f) < 0.06f,
                    "default note aspect was distorted to " + aspect.ToString("F3"));

                Bitmap[] holds = (Bitmap[])typeof(OverlayForm)
                    .GetField("cNotesL", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay);
                Assert(holds[0] != null && holds[1] != null && holds[2] != null && holds[3] != null,
                    "default hold textures were replaced by flat rectangles");
                Assert(holds[0].Width >= (int)(notes[0].Width * 0.9f),
                    "hold body was much narrower than its note head: body=" +
                    holds[0].Width + " head=" + notes[0].Width);
                Color blueHold = holds[0].GetPixel(holds[0].Width / 2, holds[0].Height / 2);
                Color whiteHold = holds[2].GetPixel(holds[2].Width / 2, holds[2].Height / 2);
                Assert(blueHold.A > 60 && blueHold.B > 180 && blueHold.B > blueHold.R + 20,
                    "left-hand hold texture was not translucent blue: " + blueHold);
                Assert(whiteHold.A > 60 && whiteHold.R > 220 && whiteHold.G > 220 && whiteHold.B > 220,
                    "right-hand hold texture was not translucent white: " + whiteHold);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// The player reported stutter that is not a frame-rate problem. The cause is the
    /// published (Song, Tick) pair jittering by a few tens of milliseconds between game
    /// frames: re-basing the on-screen clock on every publish moved every note by that
    /// jitter. The smoothed clock must absorb it while still snapping to a real jump.
    /// </summary>
    private static void SmoothedClockIgnoresPublishJitter()
    {
        MethodInfo sync = typeof(LiveChart).GetMethod(
            "SyncClock", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert(sync != null, "the smoothed clock sync was not found");
        FieldInfo anchor = typeof(LiveChart).GetField(
            "anchorSong", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert(anchor != null, "the smoothed clock anchor was not found");
        using (LiveChart live = new LiveChart())
        {
            // Tick must be a real QPC value: the published song time is extrapolated from it.
            sync.Invoke(live, new object[] { new Snapshot { Song = 10.0, Pitch = 1.0, Tick = Clock.Now } });
            double anchored = (double)anchor.GetValue(live);
            Assert(Math.Abs(anchored - 10.0) < 0.005,
                "the clock did not anchor on the first published snapshot: " + anchored);

            sync.Invoke(live, new object[] { new Snapshot { Song = 10.05, Pitch = 1.0, Tick = Clock.Now } });
            double moved = (double)anchor.GetValue(live) - anchored;
            Assert(moved < 0.02,
                "50ms of publish jitter moved the on-screen clock by " +
                (moved * 1000.0).ToString("F1") + "ms");

            sync.Invoke(live, new object[] { new Snapshot { Song = 30.0, Pitch = 1.0, Tick = Clock.Now } });
            double after = (double)anchor.GetValue(live);
            Assert(Math.Abs(after - 30.0) < 0.005,
                "a real song jump did not re-sync the clock immediately: " + after);
        }
    }

    private static void NoteDisappearsAtJudgeLine()
    {
        MethodInfo crossed = typeof(OverlayForm).GetMethod(
            "IsNotePastJudge", BindingFlags.Static | BindingFlags.NonPublic);
        Assert(crossed != null, "judge-line exit check was not found");
        // (noteTop, clipBottom): the note is gone only once its whole sprite is below the line.
        bool past = (bool)crossed.Invoke(null, new object[] { 700, 673 });
        bool arriving = (bool)crossed.Invoke(null, new object[] { 640, 673 });
        Assert(past, "a note fully below the clip edge kept being drawn");
        Assert(!arriving, "a note disappeared while its top edge was still above the clip edge");
    }

    /// <summary>
    /// The regression the player reported: a note used to pop out of existence the moment
    /// its centre crossed the judge line. It must keep falling all the way through the
    /// key plane, which is what hides it.
    /// </summary>
    private static void NoteStaysVisibleUntilFullyBelowJudgeLine()
    {
        Note[] notes = { new Note { HitTime = 10.0 } };
        int[] lanes = { 1 };
        Bitmap frame;
        float judgeY, pxPerSec;
        int x;
        // 0.02s past the hit: the centre is already below the judge line, the top edge is not.
        using (OverlayForm overlay = RenderNoteLayer(notes, lanes, 10.02,
            out frame, out judgeY, out pxPerSec, out x))
        {
            Assert(ColumnHasInkAbove(frame, x, (int)judgeY),
                "a note whose centre just crossed the judge line vanished while still half visible");
            Assert(ColumnIsEmptyBelow(frame, x, (int)judgeY + 1),
                "a note leaked pixels below the judge line");
        }
    }

    /// <summary>
    /// Builds an overlay on a cleared frame surface, drops one chart into it and draws the
    /// note layer at <paramref name="song"/>. The caller owns the returned form.
    /// </summary>
    private static OverlayForm RenderNoteLayer(Note[] notes, int[] lanes, double song,
        out Bitmap frame, out float judgeY, out float pxPerSec, out int laneX)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "note_clip_test_" + Guid.NewGuid().ToString("N") + ".ini");
        OverlaySettings settings = new OverlaySettings();
        settings.UseSkin = false;
        settings.SkinSync = false;
        settings.Approach = 2.0;
        settings.ScrollSpeed = 30;
        settings.NoteHeight = 40;
        settings.W = 480;
        settings.H = 760;
        settings.Save(path);
        OverlayForm overlay = new OverlayForm(path);
        File.Delete(path);

        Type type = typeof(OverlayForm);
        type.GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(overlay, new object[] { 480, 760 });
        type.GetMethod("RebuildStaticLayer", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(overlay, new object[] { 480, 760 });
        type.GetField("notes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(overlay, notes);
        type.GetField("lanes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(overlay, lanes);

        frame = (Bitmap)type.GetField("frameBmp", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(overlay);
        Graphics graphics = (Graphics)type.GetField("frameG", BindingFlags.Instance | BindingFlags.NonPublic)
            .GetValue(overlay);
        // Only the note layer is under test: start from a fully transparent surface so any
        // pixel that ends up opaque was put there by DrawNotesFast.
        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        graphics.Clear(Color.Transparent);
        graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceOver;

        type.GetMethod("DrawNotesFast", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(overlay, new object[] { song });

        object layout = type.GetMethod("GetLayout", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(overlay, new object[] { 480, 760 });
        judgeY = (float)layout.GetType().GetField("JudgeY").GetValue(layout);
        pxPerSec = (float)layout.GetType().GetField("PxPerSec").GetValue(layout);
        float[] colX = (float[])layout.GetType().GetField("ColX").GetValue(layout);
        float colW = (float)layout.GetType().GetField("ColW").GetValue(layout);
        laneX = (int)(colX[lanes[0]] + colW / 2f);
        return overlay;
    }

    /// <summary>Bottom edge the note layer is clipped at, i.e. the key plane bottom.</summary>
    private static int ClipEdge(OverlayForm overlay)
    {
        object layout = typeof(OverlayForm).GetMethod("GetLayout", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(overlay, new object[] { 480, 760 });
        float judgeY = (float)layout.GetType().GetField("JudgeY").GetValue(layout);
        return (int)Math.Ceiling(judgeY) + 1;
    }

    private static bool ColumnIsEmptyBelow(Bitmap frame, int x, int fromY)
    {
        for (int y = Math.Max(0, fromY); y < frame.Height; y++)
            if (frame.GetPixel(x, y).A != 0) return false;
        return true;
    }

    private static bool ColumnHasInkAbove(Bitmap frame, int x, int toY)
    {
        for (int y = 0; y < Math.Min(frame.Height, toY); y++)
            if (frame.GetPixel(x, y).A != 0) return true;
        return false;
    }

    private static void NoteIsClippedAtJudgeLine()
    {
        Note[] notes = { new Note { HitTime = 10.0 } };
        int[] lanes = { 1 };
        Bitmap frame;
        float judgeY, pxPerSec;
        int x;
        using (OverlayForm overlay = RenderNoteLayer(notes, lanes, 9.98,
            out frame, out judgeY, out pxPerSec, out x))
        {
            int headY = (int)(judgeY - 0.02f * pxPerSec);
            Color head = frame.GetPixel(x, headY);
            Assert(head.A != 0, "a note above the judge line was not drawn at all");
            int clipBottom = ClipEdge(overlay);
            Assert(ColumnIsEmptyBelow(frame, x, clipBottom),
                "a note still above the judge line leaked pixels below the key plane at y>=" + clipBottom);
        }
    }

    private static void NotePastJudgeLineDrawsNothing()
    {
        Note[] notes = { new Note { HitTime = 10.0 } };
        int[] lanes = { 1 };
        Bitmap frame;
        float judgeY, pxPerSec;
        int x;
        using (OverlayForm overlay = RenderNoteLayer(notes, lanes, 10.9,
            out frame, out judgeY, out pxPerSec, out x))
        {
            Assert(ColumnIsEmptyBelow(frame, x, 0),
                "a note that already left the key plane was still drawn somewhere in its lane");
        }
    }

    private static void HoldHeadDropsAtJudgeLine()
    {
        Note[] notes = { new Note { HitTime = 10.0, HoldSeconds = 0.5 } };
        int[] lanes = { 1 };
        Bitmap frame;
        float judgeY, pxPerSec;
        int x;
        using (OverlayForm overlay = RenderNoteLayer(notes, lanes, 10.2,
            out frame, out judgeY, out pxPerSec, out x))
        {
            Assert(ColumnIsEmptyBelow(frame, x, ClipEdge(overlay)),
                "a hold leaked pixels below the key plane");
            Assert(ColumnHasInkAbove(frame, x, (int)judgeY),
                "the hold body vanished when its head crossed the judge line");
        }
    }

    private static void HoldsRenderOpaqueHeadThenTranslucentBody()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "hold_layering_test_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            OverlaySettings settings = new OverlaySettings();
            settings.UseSkin = false;
            settings.SkinSync = false;
            settings.Approach = 2.0;
            settings.ScrollSpeed = 30;
            settings.NoteHeight = 40;
            settings.Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                Type type = typeof(OverlayForm);
                type.GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                type.GetMethod("RebuildStaticLayer", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                Note[] notes = { new Note { HitTime = 10.0, HoldSeconds = 0.5 } };
                int[] lanes = { 1 };
                type.GetField("notes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(overlay, notes);
                type.GetField("lanes", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(overlay, lanes);
                type.GetMethod("DrawNotesFast", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 9.8 });

                object layout = type.GetMethod("GetLayout", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                float judgeY = (float)layout.GetType().GetField("JudgeY").GetValue(layout);
                float pxPerSec = (float)layout.GetType().GetField("PxPerSec").GetValue(layout);
                float[] colX = (float[])layout.GetType().GetField("ColX").GetValue(layout);
                float colW = (float)layout.GetType().GetField("ColW").GetValue(layout);
                int x = (int)(colX[1] + colW / 2f);
                int headY = (int)(judgeY - 0.2f * pxPerSec);
                int bodyY = (int)(judgeY - 0.45f * pxPerSec);
                Bitmap frame = (Bitmap)type.GetField("frameBmp", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay);
                Color head = frame.GetPixel(x, headY);
                Color body = frame.GetPixel(x, bodyY);
                Assert(head.A >= 220, "hold head was not opaque: " + head);
                Assert(body.A < head.A - 20,
                    "hold body was not translucent; head=" + head + " body=" + body);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static bool IsBlue(Color color)
    {
        return color.A > 150 && color.B > 180 && color.B > color.R + 20;
    }

    private static bool IsWhite(Color color)
    {
        return color.A > 150 && color.R > 220 && color.G > 220 && color.B > 220;
    }

    private static void ScrollSpeedWorksWithoutSkinPrerequisites()
    {
        float slow = LayoutPixelsPerSecond(30);
        float fast = LayoutPixelsPerSecond(60);
        Assert(slow > 0, "slow layout did not produce a falling speed");
        Assert(Math.Abs(fast / slow - 2.0f) < 0.03f,
            "scroll speed 60 produced " + fast + "px/s vs " + slow +
            "px/s at speed 30; ratio=" + (fast / slow));
    }

    private static float LayoutPixelsPerSecond(double scrollSpeed)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "scroll_speed_test_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            OverlaySettings settings = new OverlaySettings();
            settings.UseSkin = false;
            settings.SkinSync = false;
            settings.Approach = 2.0;
            settings.ScrollSpeed = scrollSpeed;
            settings.Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                object layout = typeof(OverlayForm)
                    .GetMethod("GetLayout", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { 480, 760 });
                return (float)layout.GetType().GetField("PxPerSec").GetValue(layout);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void VisibleNoteRangeSkipsDistantNotes()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "visible_range_test_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            OverlaySettings settings = new OverlaySettings();
            settings.Approach = 1.0;
            settings.ScrollSpeed = 30;
            settings.Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                Note[] notes = new Note[10000];
                for (int i = 0; i < notes.Length; i++)
                {
                    notes[i].HitTime = i * 0.1;
                    notes[i].HoldSeconds = -1;
                }
                typeof(OverlayForm).GetField("notes", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(overlay, notes);

                MethodInfo rangeMethod = typeof(OverlayForm).GetMethod(
                    "TryGetVisibleNoteRange", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(rangeMethod != null, "visible note range lookup was not found");
                object[] args = { 900.0, 0, 0 };
                bool visible = (bool)rangeMethod.Invoke(overlay, args);
                int start = (int)args[1];
                int end = (int)args[2];
                Assert(visible, "a note near 900s was not visible");
                Assert(start > 8990 && end < 9030,
                    "renderer scanned [" + start + "," + end + ") instead of the visible window");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void VisibleRangeKeepsLongHolds()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "visible_hold_test_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            OverlaySettings settings = new OverlaySettings();
            settings.Approach = 1.0;
            settings.ScrollSpeed = 30;
            settings.Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                Note[] notes = new Note[1000];
                for (int i = 0; i < notes.Length; i++)
                {
                    notes[i].HitTime = (i + 1) * 0.1;
                    notes[i].HoldSeconds = -1;
                }
                notes[0].HoldSeconds = 100;
                typeof(OverlayForm).GetField("notes", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(overlay, notes);

                MethodInfo rangeMethod = typeof(OverlayForm).GetMethod(
                    "TryGetVisibleNoteRange", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(rangeMethod != null, "visible note range lookup was not found");
                object[] args = { 50.0, 0, 0 };
                bool visible = (bool)rangeMethod.Invoke(overlay, args);
                int start = (int)args[1];
                Assert(visible, "the active long hold was culled");
                // Holds no longer widen the ordinary note window: the window is free to
                // skip the 100s hold, as long as the separate hold index still carries it.
                Assert(start > 400,
                    "the ordinary note window still started at " + start +
                    " because of the long hold");
                int holds = (int)typeof(OverlayForm)
                    .GetField("holdCount", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay);
                Assert(holds == 1, "the long hold was not indexed separately: holds=" + holds);
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void BusySnapshotReadDoesNotBlock()
    {
        int pid = Process.GetCurrentProcess().Id;
        using (MemoryMappedFile map = MemoryMappedFile.CreateNew(
            "Local\\FrostBeat.ReadOnly." + pid, 4 * 1024 * 1024))
        using (MemoryMappedViewAccessor view = map.CreateViewAccessor())
        {
            view.Write(0, 1); // writer is mid-update
            using (MmfReader reader = new MmfReader())
            {
                Stopwatch sw = Stopwatch.StartNew();
                reader.Read(pid, false);
                sw.Stop();
                Assert(sw.Elapsed.TotalMilliseconds < 15.0,
                    "busy shared-memory read blocked the render tick for " +
                    sw.Elapsed.TotalMilliseconds.ToString("F1") + "ms");
            }
        }
    }

    private static void BusySnapshotKeepsLiveChartConnected()
    {
        int pid = Process.GetCurrentProcess().Id;
        int previousForcedPid = GameFinder.ForcedPid;
        try
        {
            using (MemoryMappedFile map = MemoryMappedFile.CreateNew(
                "Local\\FrostBeat.ReadOnly." + pid, 4 * 1024 * 1024))
            using (MemoryMappedViewAccessor view = map.CreateViewAccessor())
            using (LiveChart live = new LiveChart())
            {
                view.Write(0, 2);
                view.Write(4, Wire.Magic);
                view.Write(8, pid);
                view.Write(12, 1 | 16);
                view.Write(16, 1);
                view.Write(20, 1);
                view.Write(48, 1.0);
                GameFinder.ForcedPid = pid;
                live.Tick();
                Assert(live.Connected, "a stable snapshot did not connect");

                view.Write(0, 3); // writer enters its update section
                live.Tick();
                Assert(live.Connected, "a transient busy snapshot disconnected the chart");
            }
        }
        finally
        {
            GameFinder.ForcedPid = previousForcedPid;
        }
    }

    private static void PlanHeaderStaysAbovePlayfield()
    {
        string settings = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "layout_header_test_" + Guid.NewGuid().ToString("N") + ".ini");
        OverlayForm overlay = null;
        try
        {
            File.WriteAllText(settings,
                "useSkin=0\r\nshowLabels=1\r\nshowTitle=1\r\nshowStatus=1\r\nshowPlan=1\r\nw=480\r\nh=760\r\n");
            overlay = new OverlayForm(settings);
            object layout = typeof(OverlayForm).GetMethod(
                "GetLayout", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            float top = (float)layout.GetType().GetField("Top").GetValue(layout);
            Assert(top >= 64f, "playfield starts at y=" + top + ", which clips the plan line");
        }
        finally
        {
            if (overlay != null) overlay.Dispose();
            if (File.Exists(settings)) File.Delete(settings);
        }
    }

    private static void AppearanceExposesFpsSwitch()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ModernCheckBox box = FindTagged<ModernCheckBox>(form, "showFps");
            Assert(box != null, "FPS monitor ModernCheckBox was not found");
        }
    }

    private static void AppearanceEditsWindowHeightAndNoteHeight()
    {
        OverlaySettings initial = new OverlaySettings();
        initial.H = 777;
        initial.KeyHeight = 50;
        using (SettingsForm form = new SettingsForm(initial))
        {
            form.ShowInTaskbar = false;
            form.Location = new System.Drawing.Point(-32000, -32000);
            form.Show();
            Application.DoEvents();

            DarkNumericUpDown height = FindTagged<DarkNumericUpDown>(form, "height");
            DarkNumericUpDown noteHeight = FindTagged<DarkNumericUpDown>(form, "noteHeight");
            Assert(height != null, "window height editor was not found");
            Assert(noteHeight != null, "note height editor was not found");
            Assert(height.Value == 777, "window height showed " + height.Value + ", expected 777");

            height.Value = 812;
            noteHeight.Value = 500;
            OverlaySettings applied = ReadSettingsSnapshot(form);
            Assert(applied.H == 812, "window height was not applied");
            FieldInfo noteHeightField = typeof(OverlaySettings).GetField("NoteHeight");
            Assert(noteHeightField != null, "note height setting does not exist");
            Assert((int)noteHeightField.GetValue(applied) == 500, "note height was not applied");
            Assert(applied.KeyHeight == 46, "receptor key height was not reset to its default");
        }
    }

    private static void MainAppearanceControlsUseNumericFields()
    {
        OverlaySettings initial = new OverlaySettings();
        using (SettingsForm form = new SettingsForm(initial))
        {
            form.CreateControl();
            form.PerformLayout();
            DarkNumericUpDown opacity = FindTagged<DarkNumericUpDown>(form, "opacity");
            DarkNumericUpDown width = FindTagged<DarkNumericUpDown>(form, "width");
            DarkNumericUpDown fallTime = FindTagged<DarkNumericUpDown>(form, "approach");
            Assert(opacity != null, "opacity is not a DarkNumericUpDown");
            Assert(width != null, "window width is not a DarkNumericUpDown");
            Assert(fallTime != null, "note fall time is not a DarkNumericUpDown");

            opacity.Value = 73;
            width.Value = 600;
            fallTime.Value = 1.25m;
            OverlaySettings applied = ReadSettingsSnapshot(form);
            Assert(applied.Opacity == 73, "opacity numeric value was not applied");
            Assert(applied.W == 600, "window width numeric value was not applied");
            Assert(Math.Abs(applied.Approach - 1.25) < 0.001,
                "note fall time was applied as " + applied.Approach);
        }
    }

    private static void LegacyKeyHeightStaysDefault()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "legacy_key_height_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            File.WriteAllText(path, "keyHeight=500\r\n");
            OverlaySettings settings = OverlaySettings.Load(path);
            Assert(settings.KeyHeight == 46,
                "legacy key height changed the receptor size to " + settings.KeyHeight);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static void NoteHeightControlsRenderedNotes()
    {
        string settings = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "note_height_test_" + Guid.NewGuid().ToString("N") + ".ini");
        OverlayForm overlay = null;
        try
        {
            File.WriteAllText(settings,
                "useSkin=0\r\nnoteHeight=120\r\nw=480\r\nh=760\r\n");
            overlay = new OverlayForm(settings);
            typeof(OverlayForm).GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            typeof(OverlayForm).GetMethod("RebuildStaticLayer", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            Bitmap[] notes = (Bitmap[])typeof(OverlayForm)
                .GetField("cNotes", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(overlay);
            Bitmap[] holdHeads = (Bitmap[])typeof(OverlayForm)
                .GetField("cNotesH", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(overlay);
            Assert(notes[0] != null && notes[0].Height == 120,
                "rendered note height was " + (notes[0] == null ? "null" : notes[0].Height.ToString()));
            Assert(holdHeads[0] != null && holdHeads[0].Height == 120,
                "rendered hold-head height was " +
                (holdHeads[0] == null ? "null" : holdHeads[0].Height.ToString()));
        }
        finally
        {
            if (overlay != null)
            {
                typeof(OverlayForm).GetMethod("DisposeCaches", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, null);
                OsuSkin skin = typeof(OverlayForm)
                    .GetField("skin", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay) as OsuSkin;
                if (skin != null) skin.Dispose();
                overlay.Dispose();
            }
            if (File.Exists(settings)) File.Delete(settings);
        }
    }

    private static void FpsCapsuleUsesOpaqueBackground()
    {
        string settings = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "fps_capsule_test_" + Guid.NewGuid().ToString("N") + ".ini");
        OverlayForm overlay = null;
        try
        {
            File.WriteAllText(settings, "useSkin=0\r\nshowFps=1\r\nw=480\r\nh=760\r\n");
            overlay = new OverlayForm(settings);
            typeof(OverlayForm).GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            FieldInfo field = typeof(OverlayForm).GetField("fpsBgBrush", BindingFlags.Instance | BindingFlags.NonPublic);
            SolidBrush brush = (SolidBrush)field.GetValue(overlay);
            Assert(brush.Color.A >= 240,
                "FPS background alpha was " + brush.Color.A + ", expected an opaque capsule");
        }
        finally
        {
            if (overlay != null)
            {
                typeof(OverlayForm).GetMethod("DisposeCaches", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, null);
                FieldInfo skinField = typeof(OverlayForm).GetField("skin", BindingFlags.Instance | BindingFlags.NonPublic);
                OsuSkin skin = skinField.GetValue(overlay) as OsuSkin;
                if (skin != null) skin.Dispose();
                overlay.Dispose();
            }
            if (File.Exists(settings)) File.Delete(settings);
        }
    }

    private static void FpsMonitorExposesTailFrameTime()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "fps_tail_test_" + Guid.NewGuid().ToString("N") + ".ini");
        try
        {
            new OverlaySettings().Save(path);
            using (OverlayForm overlay = new OverlayForm(path))
            {
                Type type = typeof(OverlayForm);
                long[] intervals = new long[120];
                for (int i = 0; i < intervals.Length; i++)
                    intervals[i] = Clock.Frequency / 100; // 10ms
                intervals[intervals.Length - 1] = Clock.Frequency / 20; // one 50ms stall
                type.GetField("frameIntervals", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(overlay, intervals);
                type.GetField("frameIntervalCount", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(overlay, intervals.Length);
                type.GetField("fpsText", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(overlay, "");
                type.GetMethod("UpdateFpsText", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, new object[] { Clock.Now });
                string text = (string)type.GetField("fpsText", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay);
                Assert(text != null && text.Contains("P99"),
                    "FPS text hid the tail frame: \"" + text + "\"");
                Assert(text.Contains("MAX 50.0"),
                    "FPS text hid the worst frame: \"" + text + "\"");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void DynamicTextUsesGrayscaleSourceOver()
    {
        string settings = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,
            "dynamic_text_test_" + Guid.NewGuid().ToString("N") + ".ini");
        OverlayForm overlay = null;
        try
        {
            File.WriteAllText(settings, "useSkin=0\r\nshowFps=1\r\nw=480\r\nh=760\r\n");
            overlay = new OverlayForm(settings);
            typeof(OverlayForm).GetMethod("EnsureSurfaces", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(overlay, new object[] { 480, 760 });
            Graphics graphics = (Graphics)typeof(OverlayForm)
                .GetField("frameG", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(overlay);
            Assert(graphics.CompositingMode == System.Drawing.Drawing2D.CompositingMode.SourceOver,
                "dynamic graphics still overwrite alpha with SourceCopy");
            Assert(graphics.TextRenderingHint == System.Drawing.Text.TextRenderingHint.AntiAlias,
                "dynamic text still uses subpixel rendering: " + graphics.TextRenderingHint);
        }
        finally
        {
            if (overlay != null)
            {
                typeof(OverlayForm).GetMethod("DisposeCaches", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(overlay, null);
                OsuSkin skin = typeof(OverlayForm)
                    .GetField("skin", BindingFlags.Instance | BindingFlags.NonPublic)
                    .GetValue(overlay) as OsuSkin;
                if (skin != null) skin.Dispose();
                overlay.Dispose();
            }
            if (File.Exists(settings)) File.Delete(settings);
        }
    }

    private static void SwitchingSectionsDisposesPreviousCards()
    {
        using (SettingsForm form = new SettingsForm(new OverlaySettings()))
        {
            form.ShowInTaskbar = false;
            form.Location = new System.Drawing.Point(-32000, -32000);
            form.Show();
            Application.DoEvents();
            form.PerformLayout();

            Panel content = null;
            Button skinButton = null;
            foreach (Control control in DescendantsAndSelf(form))
            {
                Panel panel = control as Panel;
                if (panel != null && "settingsContent".Equals(Convert.ToString(panel.Tag, CultureInfo.InvariantCulture))) content = panel;
                foreach (Control child in control.Controls)
                {
                    Button button = child as Button;
                    if (button != null && button.Text.Contains("皮肤")) skinButton = button;
                }
            }

            Assert(content != null, "content panel was not found");
            Assert(skinButton != null, "skin navigation button was not found");
            Control[] previous = new Control[content.Controls.Count];
            content.Controls.CopyTo(previous, 0);
            Assert(previous.Length > 0, "appearance section created no cards");

            skinButton.PerformClick();
            Application.DoEvents();
            foreach (Control oldCard in previous)
                Assert(oldCard.IsDisposed, "switching sections leaked " + oldCard.GetType().Name +
                    ": parent=" + (oldCard.Parent == null ? "null" : oldCard.Parent.GetType().Name) +
                    ", currentCount=" + content.Controls.Count);
        }
    }

    private static void EverySettingsSectionFitsItsCards()
    {
        using (SettingsForm form = new SettingsForm(new OverlaySettings()))
        {
            form.ShowInTaskbar = false;
            form.Location = new System.Drawing.Point(-32000, -32000);
            form.Show();
            Application.DoEvents();
            form.PerformLayout();

            Panel content = null;
            Button[] navigation = null;
            foreach (Control topLevel in DescendantsAndSelf(form))
            {
                Panel panel = topLevel as Panel;
                if (panel != null && "settingsContent".Equals(Convert.ToString(panel.Tag, CultureInfo.InvariantCulture))) content = panel;
                if (panel != null && ContainsButtonText(panel, "外观"))
                {
                    int count = 0;
                    foreach (Control child in panel.Controls)
                        if (child is Button) count++;
                    navigation = new Button[count];
                    int index = 0;
                    foreach (Control child in panel.Controls)
                        if (child is Button) navigation[index++] = (Button)child;
                }
            }

            Assert(content != null, "content panel was not found");
            Assert(navigation != null, "navigation buttons were not found");
            foreach (Button button in navigation)
            {
                button.PerformClick();
                Application.DoEvents();
                content.PerformLayout();
                foreach (Control cardControl in content.Controls)
                {
                    Panel card = cardControl as Panel;
                    if (card == null) continue;
                    foreach (Control child in card.Controls)
                    {
                        Assert(child.Right <= card.ClientSize.Width,
                            button.Text + " child extends beyond card: \"" + child.Text +
                            "\" right=" + child.Right + ", card.width=" + card.ClientSize.Width);
                    }
                    foreach (Control nested in card.Controls)
                        AssertDescendantsFitCard(button.Text, nested, 0, card.ClientSize.Width);
                }
            }
        }
    }

    private static void AssertDescendantsFitCard(string page, Control control, int parentX, int cardWidth)
    {
        int x = parentX + control.Left;
        Assert(x + control.Width <= cardWidth,
            page + " " + control.GetType().Name + " extends beyond card: " + control.Text +
            " right=" + (x + control.Width) + ", card.width=" + cardWidth);
        foreach (Control child in control.Controls)
            AssertDescendantsFitCard(page, child, x, cardWidth);
    }

    private static void SliderDragClampsAtBothEnds()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 0);
            ModernSlider slider = null;
            foreach (Control control in DescendantsAndSelf(form))
            {
                ModernSlider candidate = control as ModernSlider;
                if (candidate != null)
                {
                    slider = candidate;
                    break;
                }
            }
            Assert(slider != null, "no slider was created on the appearance page");
            SliderValuePair pair = slider.Parent as SliderValuePair;
            Assert(pair != null, "slider does not live in a SliderValuePair");
            Control pairHost = pair.Parent;
            Assert(pairHost != null, "slider row has no host");
            Assert(pair.Right <= pairHost.ClientSize.Width,
                "slider row right=" + pair.Right + " exceeds its host width=" + pairHost.ClientSize.Width);
            Assert(slider.Right <= pair.ClientSize.Width,
                "slider right=" + slider.Right + " exceeds its pair width=" + pair.ClientSize.Width);

            int oldMin = slider.Minimum;
            int oldMax = slider.Maximum;
            slider.Minimum = 10;
            slider.Maximum = 90;
            slider.Value = 50;
            Assert(slider.Value == 50, "slider did not accept an in-range value");

            MethodInfo down = typeof(ModernSlider).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo move = typeof(ModernSlider).GetMethod("OnMouseMove", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo up = typeof(ModernSlider).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(down != null && move != null && up != null, "slider mouse handlers were not found");

            down.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, -4000, slider.Height / 2, 0) });
            Assert(slider.Value == 10, "drag past the left edge did not clamp to Minimum: " + slider.Value);
            move.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, -4000, slider.Height / 2, 0) });
            Assert(slider.Value == 10, "move past the left edge did not clamp to Minimum: " + slider.Value);
            up.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, -4000, slider.Height / 2, 0) });
            Assert(!slider.Capture, "slider kept mouse capture after the left drag was released");

            down.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 4000, slider.Height / 2, 0) });
            Assert(slider.Value == 90, "drag past the right edge did not clamp to Maximum: " + slider.Value);
            move.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 4000, slider.Height / 2, 0) });
            Assert(slider.Value == 90, "move past the right edge did not clamp to Maximum: " + slider.Value);
            up.Invoke(slider, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 4000, slider.Height / 2, 0) });
            Assert(!slider.Capture, "slider kept mouse capture after the right drag was released");

            slider.Value = 500;
            Assert(slider.Value == 90, "setting a value above Maximum did not clamp: " + slider.Value);
            slider.Value = -50;
            Assert(slider.Value == 10, "setting a value below Minimum did not clamp: " + slider.Value);

            slider.Minimum = oldMin;
            slider.Maximum = oldMax;
        }
    }

    private static void NumericEditorsUseCleanRoundedTextFields()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 0);
            string[] appearanceTags = { "width", "height", "noteHeight", "targetFps", "opacity", "approach", "hdrFontSize", "subFontSize" };
            foreach (string tag in appearanceTags) AssertRoundedNumeric(form, tag);
            ShowSettingsPage(form, 2);
            string[] plannerTags = { "resetMs", "rollWindow", "mergeMs" };
            foreach (string tag in plannerTags) AssertRoundedNumeric(form, tag);

            ShowSettingsPage(form, 0);
            Label widthLabel = FindLabel(form, "宽");
            Label heightLabel = FindLabel(form, "高 px");
            DarkNumericUpDown width = FindTagged<DarkNumericUpDown>(form, "width");
            DarkNumericUpDown height = FindTagged<DarkNumericUpDown>(form, "height");
            Assert(widthLabel != null && heightLabel != null, "window size labels were not found");
            Assert(width != null && height != null, "window size fields were not found");
            Control widthField = width.Parent;
            Control heightField = height.Parent;
            Assert(widthField != null && heightField != null, "window size fields have no rounded shell");
            Assert(widthField != heightField, "window width and height share one shell");
            Assert(widthField.Top == heightField.Top && widthField.Bottom == heightField.Bottom,
                "window width and height fields are not aligned on one row");
            Assert(widthField.Height == 32 && heightField.Height == 32,
                "window size fields should be 32 px tall, got " + widthField.Height + "/" + heightField.Height);
            Assert(widthField.Right <= widthLabel.Left, "width field overlaps the width label");
            Assert(widthLabel.Right <= heightField.Left, "width label overlaps the height field");
            Assert(heightField.Right <= heightLabel.Left, "height field overlaps the height label");
            Assert(widthLabel.Width >= TextRenderer.MeasureText(widthLabel.Text, widthLabel.Font).Width,
                "width label text is clipped: width=" + widthLabel.Width);
            Assert(heightLabel.Width >= TextRenderer.MeasureText(heightLabel.Text, heightLabel.Font).Width,
                "height label text is clipped: width=" + heightLabel.Width);
        }
    }

    private static void AssertRoundedNumeric(SettingsForm form, string tag)
    {
        DarkNumericUpDown numeric = FindTagged<DarkNumericUpDown>(form, tag);
        Assert(numeric != null, "numeric setting was not found: " + tag);
        FieldBox field = numeric.Parent as FieldBox;
        Assert(field != null, "numeric setting is not wrapped in a FieldBox: " + tag);
        Assert(field.Inner == numeric, "FieldBox does not host its numeric setting: " + tag);
        Assert(field.Controls.Count == 1, "numeric field shell hosts extra controls: " + tag +
            ", count=" + field.Controls.Count);
        Assert(numeric.Controls.Count == 0, "numeric editor still contains child controls: " + tag +
            ", count=" + numeric.Controls.Count);
        Assert(numeric is TextBox, "numeric editor is not a plain text field: " + tag);
        Assert(numeric.BorderStyle == BorderStyle.None, "numeric editor still draws a native border: " + tag);
        Assert(field.Height == 32, "numeric field height=" + field.Height + ", expected 32: " + tag);
        int expectedWidth = string.Equals(tag, "opacity", StringComparison.Ordinal) ||
            string.Equals(tag, "approach", StringComparison.Ordinal) ? 68 : 86;
        Assert(field.Width == expectedWidth, "numeric field width=" + field.Width + ", expected " + expectedWidth + ": " + tag);
        Assert(numeric.Left == 9, "numeric editor left padding=" + numeric.Left + ", expected 9: " + tag);
        Assert(numeric.Width == field.ClientSize.Width - 18, "numeric text area width=" + numeric.Width +
            ", expected " + (field.ClientSize.Width - 18) + ": " + tag);
        Assert(numeric.Top >= 0 && numeric.Bottom <= field.ClientSize.Height,
            "numeric editor spills outside its rounded field: " + tag + " bounds=" + numeric.Bounds +
            ", field=" + field.ClientSize);
        Assert(numeric.Top == (field.ClientSize.Height - numeric.Height) / 2,
            "numeric editor is not vertically centered: " + tag + " top=" + numeric.Top +
            ", height=" + numeric.Height + ", field=" + field.ClientSize.Height);
        Assert(numeric.Text.Length > 0, "numeric editor does not show its value: " + tag);
        int textWidth = TextRenderer.MeasureText(numeric.Text, numeric.Font).Width;
        Assert(textWidth <= numeric.ClientSize.Width - 4, "numeric text '" + numeric.Text +
            "' does not fit the text area: " + tag + " textWidth=" + textWidth +
            ", editorWidth=" + numeric.Width);
        foreach (Control child in DescendantsAndSelf(field))
        {
            Assert(!(child is Button), "numeric field contains a button: " + tag + ", child=" + child.GetType().Name);
            Assert(!(child is UpDownBase), "numeric field contains a system numeric spinner: " + tag +
                ", child=" + child.GetType().Name);
        }
    }

    private static void NumericEditorsAcceptTypingAndClamp()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 0);
            DarkNumericUpDown opacity = FindTagged<DarkNumericUpDown>(form, "opacity");
            DarkNumericUpDown width = FindTagged<DarkNumericUpDown>(form, "width");
            ModernSlider slider = null;
            foreach (Control control in DescendantsAndSelf(form))
            {
                ModernSlider candidate = control as ModernSlider;
                if (candidate != null) { slider = candidate; break; }
            }
            Assert(opacity != null && width != null && slider != null, "numeric typing fixtures were not found");

            opacity.Text = "73";
            Assert(opacity.Value == 73, "typing a valid value did not reach Value: " + opacity.Value);
            Assert(slider.Value == 73, "typing a valid value did not sync the slider: " + slider.Value);

            opacity.Text = "999";
            Assert(opacity.Value == 73, "out-of-range text was accepted before commit: " + opacity.Value);
            bool focused = opacity.Focus();
            Assert(focused && opacity.Focused, "numeric editor could not take focus");
            width.Focus();
            Application.DoEvents();
            Assert(opacity.Value == opacity.Maximum &&
                opacity.Text == opacity.Maximum.ToString(CultureInfo.InvariantCulture),
                "out-of-range text did not clamp on leave: value=" + opacity.Value + " text=" + opacity.Text);

            width.Text = "50";
            opacity.Focus();
            Application.DoEvents();
            Assert(width.Value == width.Minimum &&
                width.Text == width.Minimum.ToString(CultureInfo.InvariantCulture),
                "below-minimum text did not clamp to Minimum: value=" + width.Value + " text=" + width.Text);

            decimal before = width.Value;
            MethodInfo keyDown = typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(keyDown != null, "Control.OnKeyDown was not found");
            keyDown.Invoke(width, new object[] { new KeyEventArgs(Keys.Up) });
            Assert(width.Value == before + width.Increment, "Up key did not step the value: " + width.Value);
            keyDown.Invoke(width, new object[] { new KeyEventArgs(Keys.Down) });
            Assert(width.Value == before, "Down key did not step the value back: " + width.Value);
        }
    }

    private static void AnimationCurvesMatchSpec()
    {
        Type easing = typeof(ModernButton).Assembly.GetType("LaneReader.Easing");
        Assert(easing != null, "Easing helper was not found");
        MethodInfo back = easing.GetMethod("EaseOutBack", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo cubic = easing.GetMethod("EaseOutCubic", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo springSoft = easing.GetMethod("SpringSoft", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo springBack = easing.GetMethod("SpringBack", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Assert(back != null && cubic != null && springSoft != null && springBack != null,
            "easing methods were not found");
        Assert((float)cubic.Invoke(null, new object[] { 0f }) == 0f && (float)cubic.Invoke(null, new object[] { 1f }) == 1f,
            "easeOutCubic must start at 0 and end at exactly 1");
        Assert((float)back.Invoke(null, new object[] { 0f }) == 0f && (float)back.Invoke(null, new object[] { 1f }) == 1f,
            "easeOutBack must start at 0 and end at exactly 1");
        float peak = 1f;
        for (int i = 0; i <= 1000; i++)
        {
            float v = (float)back.Invoke(null, new object[] { i / 1000f });
            if (v > peak) peak = v;
        }
        Assert(peak > 1.03f && peak < 1.06f, "easeOutBack overshoot must stay near 4%, got " + peak);

        // Release spring: peaks near 2.0, which makes a 0.96 -> 1.0 release overshoot by 3%-5%.
        Assert((float)springBack.Invoke(null, new object[] { 0f }) == 0f &&
               (float)springBack.Invoke(null, new object[] { 1f }) == 1f,
            "SpringBack must start at 0 and end at exactly 1");
        float releasePeak = 1f;
        for (int i = 0; i <= 1000; i++)
        {
            float v = (float)springBack.Invoke(null, new object[] { i / 1000f });
            if (v > releasePeak) releasePeak = v;
        }
        Assert(releasePeak > 1.95f && releasePeak < 2.06f,
            "SpringBack must peak near 2.0, got " + releasePeak);
        float overshoot = (0.96f + 0.04f * releasePeak) - 1f;
        Assert(overshoot > 0.03f && overshoot < 0.05f,
            "button release overshoot must stay between 3% and 5%, got " + overshoot);

        // Switch spring: a light bounce that stays visibly above its target without clipping.
        Assert((float)springSoft.Invoke(null, new object[] { 0f }) == 0f &&
               (float)springSoft.Invoke(null, new object[] { 1f }) == 1f,
            "SpringSoft must start at 0 and end at exactly 1");
        float switchPeak = 1f;
        for (int i = 0; i <= 1000; i++)
        {
            float v = (float)springSoft.Invoke(null, new object[] { i / 1000f });
            if (v > switchPeak) switchPeak = v;
        }
        Assert(switchPeak > 1.03f && switchPeak < 1.12f,
            "SpringSoft must give the switch a light bounce, got " + switchPeak);
    }

    private static void AnimationsUseSharedPumpAndSettle()
    {
        Assembly exe = typeof(ModernButton).Assembly;
        Assert(exe.GetType("LaneReader.TransitionLayer") == null,
            "the full-window transition overlay must not come back");
        Type sidebar = exe.GetType("LaneReader.SidebarPanel");
        Type scroll = exe.GetType("LaneReader.ThemedScrollPanel");
        Assert(sidebar != null && scroll != null, "sidebar / themed scroll panel types were not found");
        Type[] animated = new Type[]
        {
            typeof(ModernCheckBox), typeof(ModernButton), typeof(NavButton),
            typeof(FieldBox), typeof(ModernComboBox), sidebar, scroll
        };
        foreach (Type type in animated)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
            {
                Assert(field.FieldType != typeof(System.Windows.Forms.Timer),
                    type.Name + " must not own a per-control Timer (" + field.Name + ")");
            }
        }

        // Rapid toggles must interpolate from the current position and land exactly on target.
        using (Form host = new Form())
        {
            host.ShowInTaskbar = false;
            host.StartPosition = FormStartPosition.Manual;
            host.Location = new Point(-32000, -32000);
            host.Size = new Size(240, 160);
            ModernCheckBox toggle = new ModernCheckBox { Location = new Point(20, 20), Size = new Size(80, 26) };
            host.Controls.Add(toggle);
            host.Show();
            Application.DoEvents();
            toggle.Checked = true;
            Application.DoEvents();
            toggle.Checked = false;
            Application.DoEvents();
            toggle.Checked = true;
            PumpFor(320);
            FieldInfo animField = typeof(ModernCheckBox).GetField("anim", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(animField != null, "switch animation value field was not found");
            float anim = (float)animField.GetValue(toggle);
            Assert(toggle.Checked && anim == 1f, "rapid toggles must settle exactly on the final state, anim=" + anim);
            toggle.Checked = false;
            PumpFor(320);
            anim = (float)animField.GetValue(toggle);
            Assert(!toggle.Checked && anim == 0f, "switch must settle back to exactly 0, anim=" + anim);
        }

        // The sidebar indicator must settle exactly; the page body switches synchronously at the plain scroll position.
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            List<Button> navigation = FindNavigation(form);
            navigation[2].PerformClick();
            PumpFor(320);
            Panel side = null;
            foreach (Control control in DescendantsAndSelf(form))
            {
                if (control.GetType().Name == "SidebarPanel") { side = control as Panel; break; }
            }
            Assert(side != null, "sidebar indicator panel was not found");
            FieldInfo currentField = side.GetType().GetField("indicator", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo targetField = side.GetType().GetField("indicatorTo", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(currentField != null && targetField != null, "sidebar indicator fields were not found");
            RectangleF current = (RectangleF)currentField.GetValue(side);
            RectangleF target = (RectangleF)targetField.GetValue(side);
            Assert(Math.Abs(current.X - target.X) < 0.01f && Math.Abs(current.Y - target.Y) < 0.01f,
                "sidebar indicator did not settle on the selected item");

            navigation[4].PerformClick();
            PumpFor(320);
            FieldInfo cardField = typeof(SettingsForm).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(cardField != null, "settings scroll panel field was not found");
            object cardObject = cardField.GetValue(form);
            FieldInfo hostField = cardObject.GetType().GetField("contentHost", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo offsetField = cardObject.GetType().GetField("scrollOffset", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(hostField != null && offsetField != null, "content host fields were not found");
            Panel contentHost = (Panel)hostField.GetValue(cardObject);
            int offset = (int)offsetField.GetValue(cardObject);
            Assert(contentHost.Top == -offset,
                "content must stay on the plain scroll position: top=" + contentHost.Top + " offset=" + offset);
        }
    }

    // Pressing a button springs down to 0.96, releasing overshoots by 3%-5% and lands on 1.0;
    // moving the mouse off the pressed button restores the full scale immediately.
    private static void ButtonPressSpringsAndCancels()
    {
        using (Form host = new Form())
        {
            host.ShowInTaskbar = false;
            host.StartPosition = FormStartPosition.Manual;
            host.Location = new Point(-32000, -32000);
            host.Size = new Size(260, 160);
            ModernButton button = new ModernButton { Text = "应用", Location = new Point(20, 20), Size = new Size(120, 36) };
            host.Controls.Add(button);
            host.Show();
            Application.DoEvents();
            if (!host.ContainsFocus) { host.Activate(); PumpFor(80); }
            bool animated = host.ContainsFocus;

            MethodInfo onDown = typeof(Control).GetMethod("OnMouseDown", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo onUp = typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo onLeave = typeof(Control).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(onDown != null && onUp != null && onLeave != null, "mouse override methods were not found");
            FieldInfo animatorField = typeof(ModernButton).GetField("pressAnimator", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(animatorField != null, "press animator field was not found");
            object animator = animatorField.GetValue(button);
            PropertyInfo scaleProp = animator.GetType().GetProperty("Scale", BindingFlags.Instance | BindingFlags.Public);
            Assert(scaleProp != null, "press scale property was not found");

            onDown.Invoke(button, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0) });
            PumpFor(160);
            float pressed = (float)scaleProp.GetValue(animator, null);
            Assert(Math.Abs(pressed - 0.96f) < 0.002f, "pressed button must settle at 0.96, got " + pressed);

            onUp.Invoke(button, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0) });
            float peak = pressed;
            Stopwatch watch = Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < 340)
            {
                Application.DoEvents();
                float s = (float)scaleProp.GetValue(animator, null);
                if (s > peak) peak = s;
                System.Threading.Thread.Sleep(4);
            }
            float settled = (float)scaleProp.GetValue(animator, null);
            Assert(Math.Abs(settled - 1f) < 0.0001f, "released button must settle exactly on 1.0, got " + settled);
            if (animated)
                Assert(peak > 1.03f && peak < 1.05f, "release must overshoot by 3%-5% before settling, got peak " + peak);

            onDown.Invoke(button, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 10, 10, 0) });
            PumpFor(160);
            Assert(Math.Abs((float)scaleProp.GetValue(animator, null) - 0.96f) < 0.002f,
                "second press did not reach 0.96");
            onLeave.Invoke(button, new object[] { EventArgs.Empty });
            float restored = (float)scaleProp.GetValue(animator, null);
            Assert(Math.Abs(restored - 1f) < 0.0001f,
                "leaving a pressed button must restore scale 1.0 immediately, got " + restored);
            PumpFor(60);
            Assert(Math.Abs((float)scaleProp.GetValue(animator, null) - 1f) < 0.0001f,
                "cancelled press must stay at scale 1.0");
        }
    }

    // A page switch fades one snapshot of the new page and never repaints the label tree
    // per frame; when it settles the snapshot is gone and the content host is back at the
    // exact scroll offset, still clear of the self-drawn scrollbar strip.
    private static void PageSwitchUsesSnapshotFadeAndEndsClean()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 4);
            PumpFor(320);
            FieldInfo cardField = typeof(SettingsForm).GetField("card", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert(cardField != null, "settings scroll panel field was not found");
            object card = cardField.GetValue(form);
            Type cardType = card.GetType();
            FieldInfo hostField = cardType.GetField("contentHost", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo offsetField = cardType.GetField("scrollOffset", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo transitioningField = cardType.GetField("pageTransitioning", BindingFlags.Instance | BindingFlags.NonPublic);
            FieldInfo snapshotField = cardType.GetField("pageSnapshot", BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo begin = cardType.GetMethod("BeginPageTransition", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Assert(hostField != null && offsetField != null && transitioningField != null &&
                   snapshotField != null && begin != null, "page transition members were not found");
            Panel contentHost = (Panel)hostField.GetValue(card);
            Assert(!(bool)transitioningField.GetValue(card), "page transition must have settled");
            Assert(snapshotField.GetValue(card) == null, "page transition must dispose its snapshot");
            Assert(contentHost.Visible, "content host must be visible after switching pages");
            int offset = (int)offsetField.GetValue(card);
            Assert(contentHost.Top == -offset, "content host must sit at the plain scroll offset after the fade");

            if (!form.ContainsFocus) { form.Activate(); PumpFor(80); }
            if (form.ContainsFocus)
            {
                begin.Invoke(card, null);
                Assert((bool)transitioningField.GetValue(card), "page transition did not start");
                Assert(!contentHost.Visible, "content host must stay hidden while the snapshot fades");
                Bitmap snapshot = snapshotField.GetValue(card) as Bitmap;
                Assert(snapshot != null, "page transition snapshot was not captured");
                Assert(snapshot.Width == contentHost.Width,
                    "snapshot must cover the content area only, never the scrollbar strip");
                Assert(snapshot.Height <= contentHost.Height && snapshot.Height <= ((Control)card).ClientSize.Height,
                    "snapshot must stay inside the visible content viewport");
                PumpFor(320);
                Assert(!(bool)transitioningField.GetValue(card), "page transition did not finish");
                Assert(snapshotField.GetValue(card) == null, "snapshot must be disposed after the transition");
                Assert(contentHost.Visible, "content host must come back after the transition");
                Assert(contentHost.Top == -offset, "content host must not drift after the fade");
            }
        }
    }

    // Text-heavy pages must not rebuild or re-measure their labels on every animation frame.
    private static void TextHeavyPagesUseOpaqueLabelsAndSharedResources()
    {
        Assembly exe = typeof(ModernButton).Assembly;
        Type theme = exe.GetType("LaneReader.UiTheme");
        Assert(theme != null, "UiTheme was not found");
        MethodInfo makeFont = theme.GetMethod("MakeFont", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo getBrush = theme.GetMethod("GetBrush", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo getPen = theme.GetMethod("GetPen", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        Assert(makeFont != null && getBrush != null && getPen != null, "cached theme helpers were not found");

        Font fontA = (Font)makeFont.Invoke(null, new object[] { 9.5f, FontStyle.Regular });
        Font fontB = (Font)makeFont.Invoke(null, new object[] { 9.5f, FontStyle.Regular });
        Assert(ReferenceEquals(fontA, fontB), "MakeFont must reuse one cached Font instance");
        object brushA = getBrush.Invoke(null, new object[] { Color.FromArgb(18, 18, 18) });
        object brushB = getBrush.Invoke(null, new object[] { Color.FromArgb(18, 18, 18) });
        Assert(ReferenceEquals(brushA, brushB), "GetBrush must reuse one cached brush instance");
        object penA = getPen.Invoke(null, new object[] { Color.FromArgb(46, 46, 50), 1f });
        object penB = getPen.Invoke(null, new object[] { Color.FromArgb(46, 46, 50), 1f });
        Assert(ReferenceEquals(penA, penB), "GetPen must reuse one cached pen instance");

        Assert(typeof(SettingsForm).GetField("pageSlide", BindingFlags.Instance | BindingFlags.NonPublic) == null,
            "page switching must not slide or dim the whole content tree with a per-frame control tween");

        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 4);
            Panel content = FindSettingsContent(form);
            Assert(content != null && content.Controls.Count == 1, "about page card was not found");
            int textCount = 0;
            bool hasLink = false;
            foreach (Control control in DescendantsAndSelf(content.Controls[0]))
            {
                Label label = control as Label;
                if (label == null) continue;
                textCount++;
                if (label is LinkLabel) hasLink = true;
                Assert(label.BackColor.A == 255,
                    "about text must sit on an opaque background: " + label.Text.Substring(0, Math.Min(12, label.Text.Length)));
            }
            Assert(textCount >= 10, "about page lost its full text content: " + textCount);
            Assert(hasLink, "about page must keep the GitHub project link");

            // Switching away and back must rebuild the page once, with every text block intact.
            ShowSettingsPage(form, 0);
            ShowSettingsPage(form, 4);
            content = FindSettingsContent(form);
            Assert(content != null && content.Controls.Count == 1, "about page card was not rebuilt");
            int rebuiltCount = 0;
            foreach (Control control in DescendantsAndSelf(content.Controls[0]))
            {
                if (control is Label) rebuiltCount++;
            }
            Assert(rebuiltCount == textCount,
                "about page lost text blocks after switching back: " + rebuiltCount + " vs " + textCount);
        }
    }

    private static void PumpFor(int milliseconds)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(5);
        }
    }

    private static Label FindLabel(Control root, string text)
    {
        foreach (Control control in DescendantsAndSelf(root))
        {
            Label label = control as Label;
            if (label != null && label.Text == text) return label;
        }
        return null;
    }

    private static void SkinSectionExposesFileImport()
    {
        using (SettingsForm form = ShowSettingsForm(new OverlaySettings()))
        {
            ShowSettingsPage(form, 1);
            Assert(FindButton(form, "导入 .osk / PNG") != null, "skin import button was not found");
        }
    }

    private static void SkinSectionCanRestoreBuiltIn()
    {
        OverlaySettings initial = new OverlaySettings();
        initial.UseSkin = true;
        initial.SkinPath = "some-skin";
        using (SettingsForm form = ShowSettingsForm(initial))
        {
            ShowSettingsPage(form, 1);
            Button restore = FindButton(form, "恢复默认蓝白");
            Assert(restore != null, "built-in skin restore button was not found");
            restore.PerformClick();
            OverlaySettings applied = ReadSettingsSnapshot(form);
            Assert(!applied.UseSkin && applied.SkinPath.Length == 0 && applied.NoteImages,
                "restore did not select the built-in blue-white skin");
        }
    }

    private static void InnerRollCheckboxMapsToInnerRoll()
    {
        OverlaySettings initial = new OverlaySettings();
        initial.OuterRoll = true;
        using (SettingsForm form = ShowSettingsForm(initial))
        {
            ShowSettingsPage(form, 2);
            ModernCheckBox inner = FindTagged<ModernCheckBox>(form, "outerRoll");
            Assert(inner != null, "inner-roll switch was not found");
            Assert(inner.Checked, "current inward-roll behavior did not show as inner roll");
            inner.Checked = false;
            OverlaySettings applied = ReadSettingsSnapshot(form);
            Assert(!applied.OuterRoll, "clearing inner roll did not select the alternate behavior");
        }
    }

    private static void PlannerSummaryNamesInnerRoll()
    {
        List<Note> notes = new List<Note>();
        notes.Add(new Note { HitTime = 1.0 });
        notes.Add(new Note { HitTime = 1.1 });
        notes.Add(new Note { HitTime = 1.2 });
        TimeResetPlanner.Result result = TimeResetPlanner.Assign(notes, 165, true, false);
        Assert(result.Summary.Contains("inner roll"),
            "planner summary used the wrong roll name: " + result.Summary);
    }

    private static TextBox FindTaggedTextBox(Control parent, string tag)
    {
        foreach (Control child in parent.Controls)
        {
            TextBox text = child as TextBox;
            if (text != null && text.Tag != null && text.Tag.ToString() == tag) return text;
            TextBox nested = FindTaggedTextBox(child, tag);
            if (nested != null) return nested;
        }
        return null;
    }

    private static CheckBox FindCheckBox(Control parent, string text)
    {
        foreach (Control child in parent.Controls)
        {
            CheckBox box = child as CheckBox;
            if (box != null && box.Text == text) return box;
            CheckBox nested = FindCheckBox(child, text);
            if (nested != null) return nested;
        }
        return null;
    }

    private static OverlaySettings ReadSettingsSnapshot(SettingsForm form)
    {
        typeof(SettingsForm).GetMethod("ReadAll", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(form, null);
        FieldInfo cfg = typeof(SettingsForm).GetField("cfg", BindingFlags.Instance | BindingFlags.NonPublic);
        return (OverlaySettings)cfg.GetValue(form);
    }

    private static void OpeningSettingsPreservesHiddenAppearance()
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout_test_overlay.ini");
        try
        {
            File.WriteAllText(path,
                "source=live\r\nw=480\r\nh=655\r\nstageBg=123456\r\njudgeLineA=99\r\nshowTitle=0\r\nshowFps=0\r\n");
            using (OverlayForm overlay = new OverlayForm(path))
            {
                MethodInfo clone = typeof(OverlayForm).GetMethod(
                    "CloneCfg", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert(clone != null, "clone method was not found");
                OverlaySettings snapshot = clone.Invoke(overlay, null) as OverlaySettings;
                Assert(snapshot != null, "settings snapshot was not created");
                Assert(snapshot.H == 655,
                    "settings snapshot height was " + snapshot.H + ", expected 655");
                Assert(snapshot.StageBg == "123456",
                    "hidden stage colour became " + snapshot.StageBg + ", expected 123456");
                Assert(snapshot.JudgeLineA == 99,
                    "hidden judge-line alpha became " + snapshot.JudgeLineA + ", expected 99");
                Assert(!snapshot.ShowTitle,
                    "hidden title visibility was reset");
                Assert(!snapshot.ShowFps,
                    "hidden FPS visibility was reset");
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void UnwritableSettingsFallBackToPortableFile()
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout_fallback_test");
        string locked = Path.Combine(dir, "overlay.ini");
        string portable = Path.Combine(dir, "portable.ini");
        string blocker = locked + ".tmp";
        Type program = typeof(OverlayForm).Assembly.GetType("LaneReader.Program");
        FieldInfo fallbackField = program == null ? null : program.GetField(
            "FallbackSettingsPath", BindingFlags.Static | BindingFlags.Public);
        FieldInfo pathField = typeof(OverlayForm).GetField(
            "settingsPath", BindingFlags.Instance | BindingFlags.NonPublic);
        MethodInfo persist = typeof(OverlayForm).GetMethod(
            "PersistSettings", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert(program != null && fallbackField != null,
            "Program.FallbackSettingsPath was not found");
        Assert(pathField != null && persist != null,
            "OverlayForm persistence members were not found");

        object previousFallback = fallbackField.GetValue(null);
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(locked, "source=live\r\nh=655\r\n");
            // Save writes through "path + .tmp"; a directory of that name makes every
            // write fail deterministically, without touching file permissions.
            Directory.CreateDirectory(blocker);

            using (OverlayForm overlay = new OverlayForm(locked))
            {
                fallbackField.SetValue(null, null);
                bool threw = false;
                try { persist.Invoke(overlay, new object[] { true }); }
                catch (TargetInvocationException) { threw = true; }
                Assert(threw, "a failure with no fallback was reported as a success");

                fallbackField.SetValue(null, portable);
                persist.Invoke(overlay, new object[] { true });
                Assert(File.Exists(portable), "the portable fallback file was not written");
                Assert(string.Equals((string)pathField.GetValue(overlay), portable,
                        StringComparison.OrdinalIgnoreCase),
                    "the live settings path did not move to the fallback file");
                Assert(fallbackField.GetValue(null) == null,
                    "the fallback path was not cleared after a successful write");

                OverlaySettings reloaded = OverlaySettings.Load(portable);
                Assert(reloaded.H == 655,
                    "the fallback file lost the loaded height: " + reloaded.H);
            }
        }
        finally
        {
            fallbackField.SetValue(null, previousFallback);
            try { if (Directory.Exists(blocker)) Directory.Delete(blocker, true); } catch { }
            try { if (File.Exists(locked)) File.Delete(locked); } catch { }
            try { if (File.Exists(portable)) File.Delete(portable); } catch { }
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }
    }

    private static void TitlesAreCleanedBeforeDisplay()
    {
        Assert(TitleText.Clean("PLUM MEGAMIX</size>") == "PLUM MEGAMIX",
            "closing rich-text tag was not stripped");
        Assert(TitleText.Clean("<b>Song</b> &amp; <size=120%>Echo&lt;3</size>") == "Song & Echo<3",
            "markup/entities were not cleaned: " + TitleText.Clean("<b>Song</b> &amp; <size=120%>Echo&lt;3</size>"));
        Assert(TitleText.Clean("") == "", "empty title should stay empty");
    }

    private static void GarbledLaneLabelsFallBackToDefault()
    {
        Assert(OverlaySettings.NormalizeLaneLabels("2ep=") == "DFJK",
            "garbled labels were kept: " + OverlaySettings.NormalizeLaneLabels("2ep="));
        Assert(OverlaySettings.NormalizeLaneLabels("AB12") == "AB12",
            "valid labels were rejected");
        Assert(OverlaySettings.NormalizeLaneLabels("D") == "DFJK",
            "too-short labels were accepted");
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout_labels_test.ini");
        try
        {
            File.WriteAllText(path, "source=live\r\nlaneLabels=2ep=\r\nw=480\r\nh=760\r\n");
            OverlaySettings loaded = OverlaySettings.Load(path);
            Assert(loaded.LaneLabels == "DFJK",
                "settings load kept garbled labels: " + loaded.LaneLabels);
        }
        finally { File.Delete(path); }
    }

    private static void OversizedWindowIsClampedToScreen()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "layout_bounds_test.ini");
        try
        {
            File.WriteAllText(path, "source=live\r\nx=" + (wa.Right + 500) + "\r\ny=-300\r\nw=494\r\nh=" + (wa.Height + 400) + "\r\n");
            using (OverlayForm overlay = new OverlayForm(path))
            {
                Screen home = Screen.FromRectangle(overlay.Bounds);
                Rectangle homeWa = home.WorkingArea;
                Assert(overlay.Height <= homeWa.Height && overlay.Width <= homeWa.Width,
                    "oversized overlay not clamped: " + overlay.Bounds);
                Assert(overlay.Left >= homeWa.Left && overlay.Right <= homeWa.Right,
                    "overlay left/right off-screen: " + overlay.Bounds);
                Assert(overlay.Top >= homeWa.Top && overlay.Bottom <= homeWa.Bottom,
                    "overlay top/bottom off-screen: " + overlay.Bounds);
            }
        }
        finally { File.Delete(path); }
    }

    private static bool ContainsButtonText(Control parent, string text)
    {
        foreach (Control control in parent.Controls)
        {
            Button button = control as Button;
            if (button != null && button.Text == text) return true;
        }
        return false;
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            failures++;
            Console.WriteLine("FAIL " + name + ": " + ex);
        }
    }
}
