using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Inkshift
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class GameHud : MonoBehaviour
    {
        static readonly string[] Headings = { "N", "E", "S", "W" };

        VisualElement root;
        GameFlow flow;
        FeedbackAudio feedback;
        bool? lastBall;
        int lastJumps = -1;
        int lastHeading = -1;
        int lastTenths = -1;
        int lastRetries = -1;
        Label form;
        VisualElement jumps;
        Label compass;
        Label timer;
        Label retryCount;
        VisualElement blackout;
        VisualElement routePips;
        bool waitForSubmitRelease;
        public float Blackout { get; private set; }

        public void Bind(GameFlow gameFlow)
        {
            flow = gameFlow;
            feedback = GetComponent<FeedbackAudio>();
            root = GetComponent<UIDocument>().rootVisualElement;
            root.StretchToParentSize();
            form = Get<Label>("form");
            jumps = Get<VisualElement>("jumpPips");
            compass = Get<Label>("compass");
            timer = Get<Label>("timer");
            retryCount = Get<Label>("retryCount");
            blackout = Get<VisualElement>("blackout");
            routePips = Get<VisualElement>("routePips");
            Get<VisualElement>("routeGlyph").generateVisualContent += DrawTurnGlyph;
            BindClick(Get<Button>("playButton"), flow.Play);
            BindClick(Get<Button>("stagesButton"), flow.ShowStages);
            BindClick(Get<Button>("renderingLabButton"), flow.OpenRenderingLab);
            BindClick(Get<Button>("backButton"), flow.ShowTitle);
            Button pause = Get<Button>("pauseButton");
            pause.focusable = false;
            BindClick(pause, flow.Pause);
            BindClick(Get<Button>("quitButton"), flow.Quit);
            Visible("quitButton", !Application.isEditor);
            Get<VisualElement>("dialog").RegisterCallback<NavigationSubmitEvent>(evt =>
            {
                if (waitForSubmitRelease)
                    evt.StopImmediatePropagation();
            }, TrickleDown.TrickleDown);
        }

        static void DrawTurnGlyph(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            var violet = new Color32(95, 49, 159, 255);
            painter.strokeColor = violet;
            painter.fillColor = violet;
            painter.lineWidth = 7;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.BeginPath();
            painter.MoveTo(new Vector2(7, 30));
            painter.LineTo(new Vector2(7, 15));
            painter.LineTo(new Vector2(27, 15));
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(new Vector2(24, 5));
            painter.LineTo(new Vector2(35, 15));
            painter.LineTo(new Vector2(24, 25));
            painter.ClosePath();
            painter.Fill();
        }

        void Update()
        {
            if (waitForSubmitRelease && !SubmitHeld())
                waitForSubmitRelease = false;
        }

        static bool SubmitHeld()
        {
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            return (keys != null && (keys.spaceKey.isPressed || keys.enterKey.isPressed || keys.numpadEnterKey.isPressed))
                || (pad != null && pad.buttonSouth.isPressed);
        }

        public void ShowTitle(Campaign campaign)
        {
            Screen("titleScreen");
            Reveal(Get<VisualElement>("titleScreen").Q(className: "title-panel"));
            int cleared = campaign.ClearedCount;
            Get<Label>("titleProgress").text = $"{cleared:D2} / {campaign.Count:D2} ROUTES CLEARED";
            Get<Button>("playButton").text = cleared == 0 ? "START RUN" : cleared == campaign.Count ? "RUN AGAIN" : "CONTINUE RUN";
        }

        public void FocusTitle() => Focus(Get<Button>("playButton"));

        public void ShowStages(Campaign campaign)
        {
            Screen("stageScreen");
            Reveal(Get<VisualElement>("stageScreen").Q(className: "card"));
            Get<Label>("stageProgress").text = $"{campaign.ClearedCount:D2} / {campaign.Count:D2} ROUTES CLEARED";
            ScrollView list = Get<ScrollView>("stageList");
            list.Clear();
            Button first = null;
            for (int i = 0; i < campaign.Count; i++)
            {
                int index = i;
                StageInfo info = campaign[i];
                bool unlocked = campaign.IsUnlocked(i);
                float best = campaign.BestTime(i);

                var row = new Button();
                BindClick(row, () => flow.SelectStage(index));
                row.AddToClassList("stage-row");
                var number = new Label($"{i + 1:D2}") { pickingMode = PickingMode.Ignore };
                number.AddToClassList("stage-number");
                row.Add(number);

                var route = new VisualElement { pickingMode = PickingMode.Ignore };
                route.AddToClassList("stage-route");
                var title = new Label(info.Title) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("stage-name");
                var focus = new Label(info.Focus) { pickingMode = PickingMode.Ignore };
                focus.AddToClassList("caption");
                route.Add(title);
                route.Add(focus);
                row.Add(route);

                string status = best > 0f ? FormatTime(best) : campaign.IsCleared(i) ? "CLEARED" : unlocked ? "READY" : "LOCKED";
                var state = new Label(status) { pickingMode = PickingMode.Ignore };
                state.AddToClassList("stage-state");
                row.Add(state);
                row.SetEnabled(unlocked);
                list.Add(row);
                if (unlocked && first == null)
                    first = row;
            }
            Focus(first ?? Get<Button>("backButton"));
        }

        public void ShowStage(int index, int count, StageInfo stage, int checkpointCount)
        {
            Screen("stageHud");
            Get<Label>("routeId").text = $"ROUTE {index + 1:D2} / {count:D2}";
            Get<Label>("routeName").text = stage.Title.ToUpperInvariant();
            SetCheckpoint(0, checkpointCount);
        }

        public void UpdateMeters(bool ball, int jumpsLeft, int heading, float elapsed, int retries)
        {
            if (lastBall != ball)
            {
                form.text = ball ? "BALL" : "CUBE";
                form.EnableInClassList("ball", ball);
                if (lastBall.HasValue)
                    Pulse(form);
                lastBall = ball;
            }
            if (lastJumps != jumpsLeft)
            {
                for (int i = 0; i < jumps.childCount; i++)
                    jumps[i].EnableInClassList("ready", i < jumpsLeft);
                if (lastJumps >= 0)
                    Pulse(jumps);
                lastJumps = jumpsLeft;
            }
            if (lastHeading != heading)
            {
                compass.text = Headings[heading];
                if (lastHeading >= 0)
                    Pulse(compass);
                lastHeading = heading;
            }
            int tenths = Mathf.FloorToInt(elapsed * 10f);
            if (lastTenths != tenths)
            {
                timer.text = FormatTime(elapsed);
                lastTenths = tenths;
            }
            if (lastRetries != retries)
            {
                retryCount.text = $"RETRIES  {retries:D2}";
                lastRetries = retries;
            }
        }

        public void SetCheckpoint(int reached, int count)
        {
            routePips.Clear();
            for (int i = 0; i <= count; i++)
            {
                var pip = new VisualElement { pickingMode = PickingMode.Ignore };
                pip.AddToClassList("route-pip");
                pip.EnableInClassList("passed", i < reached);
                pip.EnableInClassList("current", i == reached);
                routePips.Add(pip);
            }
            Label badge = Get<Label>("checkpoint");
            badge.text = reached == 0 ? "R   Retry" : $"R   Checkpoint {reached:D2}";
            badge.EnableInClassList("reached", reached > 0);
            if (reached > 0)
                Pulse(badge);
        }

        public void ShowPause(string stageName, PlayroomLighting lighting)
        {
            ShowDialog("ROUTE PAUSED", "Paused", stageName, "RESUME", flow.Resume, "RESTART ROUTE");
            if (!lighting)
                return;

            var shading = new Button { name = "playroomShading", text = lighting.Gouraud ? "GOURAUD SHADING" : "PHONG SHADING" };
            shading.AddToClassList("action");
            shading.AddToClassList("button-quiet");
            BindClick(shading, () =>
            {
                lighting.SetGouraud(!lighting.Gouraud);
                shading.text = lighting.Gouraud ? "GOURAUD SHADING" : "PHONG SHADING";
            });
            Get<VisualElement>("dialogActions").Add(shading);
        }

        public void ShowResult(Campaign campaign, int index, float elapsed, int retries, bool best)
        {
            bool last = index == campaign.Count - 1;
            bool complete = last && campaign.ClearedCount == campaign.Count;
            string status = complete ? "ALL ROUTES CLEARED" : $"ROUTE {index + 1:D2} CLEARED";
            string result = $"{FormatTime(elapsed)}   /   {retries:D2} RETRIES";
            if (best)
                result += "   /   NEW BEST";
            ShowDialog(status, complete ? "Run complete" : campaign[index].Title, result,
                last ? "BACK TO TITLE" : "NEXT ROUTE", flow.Continue, "REPLAY ROUTE", !last);
            waitForSubmitRelease = SubmitHeld();
        }

        void ShowDialog(string eyebrow, string title, string text, string action, System.Action callback, string replay, bool showTitleAction = true)
        {
            Get<Label>("dialogEyebrow").text = eyebrow;
            Get<Label>("dialogTitle").text = title;
            Get<Label>("dialogText").text = text;
            VisualElement actions = Get<VisualElement>("dialogActions");
            actions.Clear();
            Button primary = MakeButton(action, callback, true);
            actions.Add(primary);
            actions.Add(MakeButton(replay, flow.RestartStage));
            if (showTitleAction)
                actions.Add(MakeButton("TITLE MENU", flow.LeaveStage));
            Visible("loadError", false);
            Visible("dialog", true);
            Reveal(Get<VisualElement>("dialog").Q(className: "card"));
            Focus(primary);
        }

        Button MakeButton(string title, System.Action action, bool primary = false)
        {
            var button = new Button { text = title };
            BindClick(button, action);
            button.AddToClassList("action");
            if (primary)
                button.AddToClassList("primary");
            return button;
        }

        void BindClick(Button button, System.Action action)
        {
            button.clicked += () =>
            {
                feedback.Play(SoundCue.Flip);
                action();
            };
        }

        readonly Dictionary<(VisualElement, string), IVisualElementScheduledItem> timers = new();

        void Reveal(VisualElement element) => AnimateClass(element, "enter-from", 35);
        void Pulse(VisualElement element) => AnimateClass(element, "feedback-pulse", 140);

        void AnimateClass(VisualElement element, string animation, int duration)
        {
            element.AddToClassList(animation);
            var key = (element, animation);
            if (timers.TryGetValue(key, out var previous))
                previous.Pause();
            timers[key] = element.schedule.Execute(() =>
            {
                element.RemoveFromClassList(animation);
                timers.Remove(key);
            }).StartingIn(duration);
        }

        public void CloseDialog()
        {
            waitForSubmitRelease = false;
            Visible("dialog", false);
        }
        public void SetStageHudVisible(bool visible) => Visible("stageHud", visible);
        public void ShowLoadError() => Visible("loadError", true);

        public void SetBlackout(float opacity)
        {
            Blackout = opacity;
            blackout.style.opacity = opacity;
            blackout.pickingMode = opacity > 0f ? PickingMode.Position : PickingMode.Ignore;
        }

        public void SetMenuInput(bool enabled)
        {
            Get<VisualElement>("titleScreen").SetEnabled(enabled);
            Get<VisualElement>("stageScreen").SetEnabled(enabled);
            Get<VisualElement>("dialog").SetEnabled(enabled);
        }

        void Screen(string active)
        {
            Visible("titleScreen", active == "titleScreen");
            Visible("stageScreen", active == "stageScreen");
            Visible("stageHud", active == "stageHud");
            Visible("loadError", false);
            CloseDialog();
        }

        T Get<T>(string name) where T : VisualElement => root.Q<T>(name);
        void Visible(string name, bool visible) => Get<VisualElement>(name).style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
        static void Focus(Button button) => button.schedule.Execute(() => button.Focus());

        static string FormatTime(float seconds)
        {
            int tenths = Mathf.FloorToInt(seconds * 10f);
            return $"{tenths / 600:D2}:{tenths / 10 % 60:D2}.{tenths % 10}";
        }
    }
}
