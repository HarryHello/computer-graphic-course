#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RollAndStain.Tests
{
    // EditorOnly anchors guide the keyboard. The motor, camera, checkpoint triggers
    // and exit door run normally, including scene loads and result screens.
    public sealed class CampaignPlayTests
    {
        readonly Dictionary<string, float?> timetable = new();
        Keyboard keyboard;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;
        InputSettings.BackgroundBehavior background;
        float captureDelta, timeScale;
        bool runInBackground;

        [SetUp]
        public void StartInput()
        {
            jumpCount = airJumpCount = launches = segments = 0;
            lastCommand = "";
            var settings = InputSystem.settings;
            editorInput = settings.editorInputBehaviorInPlayMode;
            background = settings.backgroundBehavior;
            runInBackground = Application.runInBackground;
            captureDelta = Time.captureDeltaTime;
            timeScale = Time.timeScale;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            Application.runInBackground = true;
            Time.captureDeltaTime = 1f / 60f;
            keyboard = InputSystem.AddDevice<Keyboard>();
        }

        [TearDown]
        public void RestoreSession()
        {
            if (keyboard != null && keyboard.added)
                InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            InputSystem.settings.backgroundBehavior = background;
            Application.runInBackground = runInBackground;
            Time.captureDeltaTime = captureDelta;
            Time.timeScale = timeScale;
            foreach (var entry in timetable)
            {
                if (entry.Value.HasValue) PlayerPrefs.SetFloat(entry.Key, entry.Value.Value);
                else PlayerPrefs.DeleteKey(entry.Key);
            }
            PlayerPrefs.Save();
            timetable.Clear();
        }

        GameFlow flow;
        ShapeMotor motor;
        QuarterCamera view;
        Rigidbody body;
        Transform target;
        LabExitDoor door;
        Transform shutter;
        Vector3 closedPosition;
        string lastCommand = "";
        int launches;
        int retryBaseline;
        int segments;
        int jumpCount;
        int airJumpCount;
        int activeCheckpoint;

        Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
        string SceneName() => SceneManager.GetActiveScene().name;
        string Floor() => motor && motor.GroundSurface ? motor.GroundSurface.name : "airborne";

        void Check(bool pass, string message)
        {
            if (!pass)
                throw new System.InvalidOperationException(message + $" | {SceneName()}, target={target?.name}, mode={flow?.CurrentMode}, pos={body?.position}, velocity={motor?.Velocity}, floor={Floor()}, cmd={lastCommand}");
        }

        void Keys(params Key[] keys)
        {
            string command = string.Join(",", keys);
            if (lastCommand == command && Keyboard.current == keyboard)
                return;
            lastCommand = command;
            keyboard.MakeCurrent();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
        }

        void Drive(Vector3 world, bool jump = false, bool diagonal = false)
        {
            var d = Quaternion.Inverse(view.ControlRotation) * Flat(world);
            var keys = new List<Key>(3);
            if (Mathf.Abs(d.x) > 0.02f && (diagonal || Mathf.Abs(d.x) >= Mathf.Abs(d.z)))
                keys.Add(d.x > 0 ? Key.D : Key.A);
            if (Mathf.Abs(d.z) > 0.02f && (diagonal || keys.Count == 0))
                keys.Add(d.z > 0 ? Key.W : Key.S);
            if (jump)
                keys.Add(Key.Space);
            Keys(keys.ToArray());
        }

        IEnumerator Until(System.Func<bool> condition, float seconds, string message, bool noFalls = true)
        {
            float deadline = Time.unscaledTime + seconds;
            while (!condition())
            {
                Check(Time.unscaledTime < deadline, message);
                if (noFalls && flow)
                    Check(flow.Retries == retryBaseline, "Unexpected route retry");
                yield return null;
            }
        }

        void Attach()
        {
            flow = UnityEngine.Object.FindFirstObjectByType<GameFlow>();
            motor = UnityEngine.Object.FindFirstObjectByType<ShapeMotor>();
            view = UnityEngine.Object.FindFirstObjectByType<QuarterCamera>();
            body = motor ? motor.GetComponent<Rigidbody>() : null;
            Check(flow && motor && view && body, "Scene is missing gameplay components");
            var campaign = flow.Campaign;
            for (int i = 0; i < campaign.Count; i++)
            {
                string key = campaign.TimeKey(i);
                if (!timetable.ContainsKey(key))
                    timetable.Add(key, PlayerPrefs.HasKey(key) ? PlayerPrefs.GetFloat(key) : (float?)null);
            }
            door = UnityEngine.Object.FindFirstObjectByType<LabExitDoor>();
            Check(door, "Route is missing a laboratory exit door");
            shutter = door.Shutter;
            Check(shutter && shutter.GetComponent<Collider>().enabled, "Route is missing a physical shutter");
            closedPosition = shutter.position;
            DeckAt(door.StagingPosition);
            DeckAt(door.InteriorPosition);
            retryBaseline = flow.Retries;
            activeCheckpoint = 0;
            motor.Feedback += cue =>
            {
                if (cue == SoundCue.Jump) jumpCount++;
                if (cue == SoundCue.AirJump) airJumpCount++;
            };
        }

        int Heading(Transform waypoint) => (Mathf.RoundToInt(waypoint.eulerAngles.y / 90f) + 4) % 4;
        bool Ball(Transform waypoint) => waypoint.name.Contains(" | BALL | ");

        BoxCollider DeckAt(Vector3 point)
        {
            bool hit = Physics.Raycast(point + Vector3.up * 1.2f, Vector3.down, out var contact,
                2f, 1, QueryTriggerInteraction.Ignore);
            Check(hit && contact.collider is BoxCollider, "Missing deck at " + point);
            return (BoxCollider)contact.collider;
        }

        void Progress()
        {
            segments++;
            ObserveCheckpoint();
        }

        void ObserveCheckpoint()
        {
            var checkpoint = flow.Checkpoint;
            if (checkpoint && checkpoint.Order > activeCheckpoint)
            {
                Check(checkpoint.Order == activeCheckpoint + 1, "Skipped a checkpoint");
                activeCheckpoint = checkpoint.Order;
                Debug.Log($"CHECKPOINT {activeCheckpoint} {checkpoint.Spawn.position}, heading={Heading(checkpoint.Spawn)}");
            }
        }

        IEnumerator Face(int heading)
        {
            while (view.Heading != heading)
            {
                int before = view.Heading;
                Keys((heading - before + 4) % 4 > 2 ? Key.Q : Key.E);
                yield return Until(() => view.Heading != before, 1f, "Failed to turn with Q/E");
                Keys();
                yield return null;
            }
        }

        IEnumerator Morph(bool ball)
        {
            if (motor.IsBall == ball)
                yield break;
            Keys(Key.Tab);
            yield return Until(() => motor.IsBall == ball, 1.3f, "Failed to change form with Tab");
            Keys();
            yield return null;
        }

        IEnumerator Walk(Vector3 point, BoxCollider destination)
        {
            for (int correction = 0; correction < 4; correction++)
            {
                var delta = Flat(point - body.position);
                float error = Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.z));
                if (error <= .58f && (destination == null || destination == motor.GroundSurface))
                    yield break;
                bool useX = Mathf.Abs(delta.x) > Mathf.Abs(delta.z);
                var axis = useX ? Vector3.right : Vector3.forward;
                float startDelta = Vector3.Dot(delta, axis);
                float direction = Mathf.Sign(startDelta);
                Drive(axis * direction);
                yield return Until(() => flow.CurrentMode != GameFlow.Mode.Running || Vector3.Dot(point - body.position, axis) * direction < .49f,
                    1.4f + error * .40f, "Cube could not reach " + point);
                Keys();
                if (flow.CurrentMode != GameFlow.Mode.Running)
                    yield break;
                yield return Until(() => motor.Grounded && Flat(motor.Velocity).sqrMagnitude < .16f,
                    .8f, "Cube could not settle on deck");
            }
            float remaining = Flat(point - body.position).magnitude;
            Check(remaining <= .86f && (destination == null || destination == motor.GroundSurface), "Cube failed to align at " + point);
        }

        IEnumerator Jump(Transform waypoint, BoxCollider destination)
        {
            var takeoff = waypoint.GetChild(0).position;
            var entry = waypoint.GetChild(1).position;
            var direction = Flat(entry - takeoff).normalized;
            var landing = entry + direction * .68f;
            var inset = destination.bounds;
            landing.x = Mathf.Clamp(landing.x, inset.min.x + .33f, inset.max.x - .33f);
            landing.z = Mathf.Clamp(landing.z, inset.min.z + .33f, inset.max.z - .33f);
            if (motor.GroundSurface == destination)
                yield break;
            yield return Walk(takeoff - direction * .10f, (BoxCollider)motor.GroundSurface);
            Check(motor.Grounded, "Lost takeoff platform before jumping");
            bool plannedSecondJump = waypoint.name.Contains(" | J2 | ");
            Vector3 Aim(Vector3 delta)
            {
                Vector3 planar = Flat(delta);
                Vector3 forward = Vector3.Project(planar, direction);
                return plannedSecondJump && (planar - forward).sqrMagnitude < .45f * .45f ? forward : planar;
            }
            int before = jumpCount;
            Drive(Aim(landing - body.position), true, true);
            yield return Until(() => jumpCount > before && !motor.Grounded, .8f, "Space failed to launch ground jump");
            float deadline = Time.unscaledTime + 3f;
            bool released = false;
            bool jumpedAgain = false;
            int secondBefore = airJumpCount;
            while (!motor.Grounded)
            {
                Check(Time.unscaledTime < deadline && flow.Retries == retryBaseline, "Jump failed to land");
                var delta = Flat(landing - body.position);
                var planar = Flat(motor.Velocity);
                bool brake = delta.magnitude < (.30f + planar.sqrMagnitude / 38f);
                var steer = brake ? Vector3.zero : delta;
                bool wantsSecond = plannedSecondJump || delta.magnitude > 1.18f;
                bool press = !released;
                if (!released && motor.Velocity.y <= 2.2f)
                {
                    released = true;
                    press = false;
                }
                else if (released && !jumpedAgain && motor.Velocity.y < .65f && wantsSecond)
                {
                    jumpedAgain = true;
                    press = true;
                }
                else if (jumpedAgain)
                {
                    press = motor.Velocity.y > 1f || airJumpCount == secondBefore;
                }
                Drive(Aim(steer), press, true);
                yield return null;
            }
            Keys();
            if (plannedSecondJump)
                Check(airJumpCount > secondBefore, "The planned second jump did not fire");
            Check(motor.GroundSurface == destination, "Jump missed " + destination.name);
            Progress();
        }

        IEnumerator RunningDoubleJump(Transform runway, Transform landing)
        {
            var direction = runway.forward;
            var takeoff = landing.GetChild(0).position;
            var destination = DeckAt(landing.position);
            int before = jumpCount, airBefore = airJumpCount;
            yield return Morph(true);
            Drive(direction);
            yield return Until(() => Vector3.Dot(takeoff - body.position, direction) <= .2f, 2f, "Missed takeoff");
            Check(motor.Grounded && motor.GroundSurface == DeckAt(runway.position), "Missed the takeoff mat");
            Progress();
            target = landing;
            Drive(direction, true);
            yield return Until(() => jumpCount > before && motor.Velocity.y < 3f, 1f, "Failed to jump off the mat");
            Drive(direction);
            yield return Until(() => motor.Velocity.y < -2f, 1f, "Did not pass the apex");
            Drive(direction, true);
            yield return Until(() => motor.Grounded, 1.5f, "Failed to land the running double jump");
            Check(airJumpCount == airBefore + 1 && motor.GroundSurface == destination, "Missed the long jump");
            Drive(direction);
            yield return Until(() => Vector3.Dot(landing.position - body.position, direction) < .3f, 1f, "Missed checkpoint");
            yield return Morph(false);
            Progress();
        }

        IEnumerator BallRun(Transform[] anchors, int begin, int end)
        {
            bool aimedAtFinish = end == anchors.Length - 1 && Ball(anchors[end]);
            var finish = anchors[end];
            var stop = DeckAt(finish.position);
            var passed = new HashSet<Collider>();
            Collider ramp = null;
            bool airborneAfterRamp = false;
            int airBefore = airJumpCount;
            bool boost = false;
            for (int i = begin + 1; i <= end; i++)
                if (Ball(anchors[i]) && anchors[i].name.Contains(" | J1 | "))
                    boost = true;
            float finishZ = finish.position.z - .16f;
            float deadline = Time.unscaledTime + 12f;
            Drive(Vector3.forward);
            while (flow.CurrentMode == GameFlow.Mode.Running)
            {
                ObserveCheckpoint();
                Check(Time.unscaledTime < deadline && flow.Retries == retryBaseline, "Ball run did not reach " + finish.name);
                if (motor.Grounded && motor.GroundSurface)
                {
                    var deck = motor.GroundSurface;
                    passed.Add(deck);
                    if (airborneAfterRamp && ramp != deck)
                    {
                        launches++;
                        Check(airJumpCount - airBefore == (boost ? 1 : 0), "Wrong jump count after ramp");
                        Debug.Log($"PASS {SceneName()} | {ramp.name} to {deck.name} | air jump={boost} | speed={Flat(motor.Velocity).magnitude:F1} m/s");
                        Drive(Vector3.forward);
                        airborneAfterRamp = false;
                        ramp = null;
                    }
                    if (deck.TryGetComponent<LaunchRamp>(out _))
                        ramp = deck;
                    if (!aimedAtFinish && deck == stop && body.position.z >= finishZ)
                        break;
                }
                else if (ramp)
                {
                    airborneAfterRamp = true;
                    if (boost && motor.Velocity.y <= .5f)
                        Drive(Vector3.forward, true);
                }
                yield return null;
            }
            if (!aimedAtFinish)
                yield return Morph(false);
            else
                Keys();
            for (int i = begin + 1; i < end; i++)
            {
                var deck = DeckAt(anchors[i].position);
                Check(passed.Contains(deck), "Ball run missed " + anchors[i].name + " on " + deck.name);
                target = anchors[i];
                Progress();
            }
            target = finish;
            if (aimedAtFinish)
                Check(flow.CurrentMode is GameFlow.Mode.Finishing or GameFlow.Mode.Cleared, "Ball left the route before reaching finish");
            Progress();
        }

        IEnumerator WatchExit(bool lastRoute)
        {
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Finishing, 1f, "Approach did not trigger the shutter sequence");
            var rear = GameObject.Find("Far wall").transform;
            Check(rear.Find("Portal west") && rear.Find("Portal east") && rear.Find("Portal above"),
                "Finish doorway is missing its surrounding wall segments");
            Check(Mathf.Abs(rear.position.z - door.transform.position.z) <= .05f,
                "Shutter is detached from the back wall");
            var heading = view.Heading;
            var form = motor.IsBall;
            var hud = flow.GetComponent<UIDocument>().rootVisualElement;
            var dialog = hud.Q("dialog");
            var gameplay = hud.Q("stageHud");
            Check(gameplay.style.display.value == DisplayStyle.None, "Gameplay HUD obscures the door animation");
            Keys(Key.W, Key.E, Key.Tab,
                 Key.Space, Key.R, Key.Escape,
                 Key.Enter);

            yield return Until(() => shutter.position.y > closedPosition.y + 0.1f, 1.2f, "Physical shutter did not begin lifting");
            Check(Vector3.Distance(Flat(motor.transform.position - door.StagingPosition), Vector3.zero) < .24f,
                "Player did not stop at the door while it lifts");
            Check(dialog.style.display.value == DisplayStyle.None, "Results preempted the shutter");
            yield return Until(() => Vector3.Dot(motor.transform.position - door.transform.position, door.Forward) > .15f,
                2.5f, "Player did not move through the opening");
            Check(shutter.GetComponent<Collider>().bounds.min.y > door.transform.position.y + 1.2f,
                "Shutter collider obstructs the opening");
            Check(dialog.style.display.value == DisplayStyle.None, "Results preempted entry");
            var clearance = Physics.OverlapBox(door.transform.position + Vector3.up * 1.25f,
                new Vector3(1.52f, .83f, .19f), door.transform.rotation, 1, QueryTriggerInteraction.Ignore);
            foreach (var overlap in clearance)
                Check(overlap.GetComponentInParent<ShapeMotor>(), "Physical portal remains blocked by " + overlap.name);

            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Cleared, 2.5f, "Result did not appear after entry");
            Check(Flat(motor.transform.position - door.InteriorPosition).magnitude < .12f, "Player failed to reach the interior");
            var paint = UnityEngine.Object.FindFirstObjectByType<PaintTrail>();
            var insideSupport = door.transform.Find("Vestibule floor").GetComponent<BoxCollider>();
            Check(motor.Grounded && motor.GroundSurface == insideSupport, "Exit movement lost its floor contact");
            Check(paint.HasFootprints(insideSupport), "No slime was deposited beyond the doorway");
            Check(!paint.HasPaint(shutter.GetComponent<BoxCollider>()), "Paint was left on the moving shutter");
            Debug.Log($"PASS {SceneName()} | slime reached vestibule in {(form ? "ball" : "cube")} form");
            Check(view.Heading == heading && motor.IsBall == form && flow.Retries == retryBaseline, "Gameplay inputs acted during the exit");
            Check(dialog.style.display.value == DisplayStyle.Flex, "Results did not render");
            var primary = dialog.Q<Button>(className: "primary");
            string expectedAction = lastRoute ? "BACK TO TITLE" : "NEXT ROUTE";
            Check(primary != null && primary.text == expectedAction, "Results did not show " + expectedAction);
            float finishTime = flow.Elapsed;
            float holdUntil = Time.unscaledTime + .2f;
            while (Time.unscaledTime < holdUntil)
            {
                Check(flow.CurrentMode == GameFlow.Mode.Cleared && flow.Elapsed == finishTime, "Result advanced under a held key");
                yield return null;
            }
            Keys();
            yield return null;
            Debug.Log($"PASS {SceneName()} | physical shutter lifted, player rolled through, results displayed over a stable run");
        }

        IEnumerator RunRoute(bool lastRoute)
        {
            Attach();
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running && motor.Grounded, 4f, "Route did not start grounded");
            var guide = GameObject.Find("Route Guide (ordered test anchors)");
            Check(guide && guide.transform.childCount > 4, "Route Guide missing");
            var anchors = new Transform[guide.transform.childCount];
            for (int i = 0; i < anchors.Length; i++) anchors[i] = guide.transform.GetChild(i);
            int startLaunches = launches;
            int startJumps = jumpCount + airJumpCount;
            int iAnchor = 0;
            Debug.Log($"START {SceneName()} ({anchors.Length} anchors)");
            while (iAnchor < anchors.Length && flow.CurrentMode == GameFlow.Mode.Running)
            {
                target = anchors[iAnchor];
                var deck = DeckAt(target.position);
                yield return Face(Heading(target));
                if (Ball(target) && iAnchor + 1 < anchors.Length && Ball(anchors[iAnchor + 1]) &&
                    anchors[iAnchor + 1].name.Contains(" | J2 | "))
                {
                    // Build up speed from the checkpoint, not from the edge of the small mat.
                    yield return RunningDoubleJump(target, anchors[iAnchor + 1]);
                    iAnchor += 2;
                    continue;
                }
                if (!motor.IsBall && target.childCount >= 2 && target.GetChild(0).name.StartsWith("TAKEOFF"))
                    yield return Jump(target, deck);
                yield return Walk(target.position, deck);
                if (flow.CurrentMode != GameFlow.Mode.Running)
                    break;
                if (Ball(target))
                {
                    yield return Morph(true);
                    int end = iAnchor + 1;
                    while (end < anchors.Length - 1 && Ball(anchors[end])) end++;
                    yield return BallRun(anchors, iAnchor, end);
                    iAnchor = end;
                    if (flow.CurrentMode != GameFlow.Mode.Running)
                        break;
                    continue;
                }
                Progress();
                iAnchor++;
            }
            Keys();
            yield return WatchExit(lastRoute);
            Check(flow.Checkpoint && flow.Checkpoint.Order == 3, "Missed the last checkpoint");
            Check(flow.Retries == retryBaseline, "Route had unintended retries");
            if (SceneName() == "Slipstream") Check(launches - startLaunches >= 2, "Both momentum launches were not observed");
            if (SceneName() == "TransferWing") Check(launches - startLaunches >= 1, "Transfer launch was not observed");
            Check(jumpCount + airJumpCount > startJumps, "No jump happened in the route");
            Debug.Log($"CLEARED {SceneName()} | {jumpCount + airJumpCount - startJumps} jumps | {launches - startLaunches} ramp launches | {flow.Retries - retryBaseline} retries");
        }

        [UnityTest]
        public IEnumerator TransferWingNeedsAirJumps()
        {
            yield return SceneManager.LoadSceneAsync("TransferWing");
            Attach();
            yield return Until(() => flow.CurrentMode == GameFlow.Mode.Running, 4f, "Route did not start");

            IEnumerator StartRun(string deck, bool ball, int heading)
            {
                Keys();
                yield return null;
                var bounds = GameObject.Find(deck).GetComponent<BoxCollider>().bounds;
                motor.Place(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z), heading, ball);
                yield return Until(() => motor.Grounded, 1f, "Could not start on " + deck);
                Keys(Key.W);
            }

            IEnumerator ExpectMiss(string label)
            {
                yield return Until(() => !motor.Grounded, 1f, "Did not leave " + label);
                yield return Until(() => motor.Grounded || body.position.y < 0f, 2f, "Still airborne");
                Check(!motor.Grounded, label + " was passable without the air jump");
            }

            yield return StartRun("Runway turn", true, 0);
            yield return Until(() => motor.Grounded && Floor() == "Transfer launch", 3f, "Missed ramp");
            yield return ExpectMiss("Ramp");

            yield return StartRun("Switchback rest", true, 3);
            var stone = GameObject.Find("Switchback stone").GetComponent<BoxCollider>();
            yield return Until(() => body.position.x < stone.bounds.min.x + .5f, 2f, "Missed mat");
            Keys(Key.W, Key.Space);
            yield return ExpectMiss("West crossing");

            var rest = GameObject.Find("Climb rest").GetComponent<BoxCollider>();
            foreach (bool ball in new[] { false, true })
            {
                yield return StartRun("Climb rest", ball, 0);
                yield return Until(() => body.position.z > rest.bounds.max.z - .85f, 2f, "Missed final edge");
                Keys(Key.W, Key.Space);
                yield return ExpectMiss("Final ledge");
            }
            Check(jumpCount == 3 && airJumpCount == 0, "Expected three full single jumps");
        }

        [UnityTest, Timeout(360000)]
        public IEnumerator KeyboardCompletesCampaign()
        {
            string[] scenes = { "FirstMarks", "Slipstream", "QuarterTurn", "TransferWing" };
            yield return SceneManager.LoadSceneAsync(scenes[0]);
            for (int i = 0; i < scenes.Length; i++)
            {
                Check(SceneName() == scenes[i], "Unexpected campaign scene");
                yield return RunRoute(i == scenes.Length - 1);
                var prior = flow;
                var hud = flow.GetComponent<GameHud>();
                flow.Continue();
                yield return Until(() => !prior || hud.Blackout > .05f, 1f, "Leaving the results did not fade to black", false);
                Check(prior, "Scene changed before the fade began");
                yield return Until(() => !prior, 8f, "Next scene did not load", false);
            }
            Check(SceneName() == "RollAndStainTitle", "The last route did not return to title");
            Debug.Log($"PASS campaign verification complete | {segments} anchor actions | {jumpCount} ground jumps | {airJumpCount} air jumps | {launches} momentum launches");
        }
    }
}
#endif
