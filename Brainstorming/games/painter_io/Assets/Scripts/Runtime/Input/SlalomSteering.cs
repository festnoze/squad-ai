// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4, agent BS): the input of the SLALOM, run by SteeringInput in
// place of its stick while the session runs the slalom control (SimConfig.Slalom). The pawn runs forward by itself; the
// player only places it sideways, by moving ExternalController.TargetX (the simulation clamps it into the corridor and
// moves the pawn toward it, then straight on):
// - touch: a relative drag. While a finger is down, moving it by d pixels moves the target by DragGain x d on screen
//   (world units through the camera). Lifting the finger keeps the target, so the pawn runs straight. A new touch anywhere
//   (not on a button) starts a new drag: no jump.
// - mouse: the same drag with the left button held.
// - keyboard: Left / Right, A / D and Q / D (both layouts) move the target at KeySpeed while held.
// The first deliberate input also sets ExternalController.Desired (straight ahead), which opens the ready gate; Desired
// itself does not steer in the slalom. The math is public and static for the EditMode tests.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PainterIO.Runtime
{
    public sealed class SlalomSteering
    {
        /// <summary>Screen distance of the target per screen distance of the finger (1 = the pawn sits under the same motion).</summary>
        public const float DragGain = 1.15f;

        /// <summary>A drag smaller than this (inches, from its press) neither moves the target nor opens the gate (a tap).</summary>
        public const float DeadZoneInches = 0.03f;

        /// <summary>Sideways speed of the target (u/s) while an arrow key is held.</summary>
        public const float KeySpeed = 22f;

        private int touchId = -1;
        private float touchLastX, touchStartX;
        private bool touchLive;
        private bool dragging;
        private float dragLastX, dragStartX;
        private bool dragLive;
        private readonly HashSet<int> down = new HashSet<int>();
        private readonly HashSet<int> downBefore = new HashSet<int>();

        /// <summary>The device that moved the target last.</summary>
        public SteeringDevice Device { get; private set; }

        /// <summary>World units of one screen pixel for an orthographic camera (2 x orthographicSize / pixelHeight).</summary>
        public static float UnitsPerPixel(float orthographicSize, float pixelHeight)
        {
            if (!(orthographicSize > 0f) || !(pixelHeight > 0f)) return 0f;
            return 2f * orthographicSize / pixelHeight;
        }

        /// <summary>The target move (u) of a finger move of dxPixels: dxPixels x unitsPerPixel x DragGain.</summary>
        public static double DragMove(float dxPixels, float unitsPerPixel) => (double)dxPixels * unitsPerPixel * DragGain;

        /// <summary>The target move (u) of the keys held for dt seconds: (right - left) x KeySpeed x dt.</summary>
        public static double KeyMove(bool left, bool right, float dt)
        {
            int dir = (right ? 1 : 0) - (left ? 1 : 0);
            return dir * KeySpeed * Math.Max(0f, dt);
        }

        /// <summary>The new target: the old one (the pawn's x when there was none) plus the move.</summary>
        public static double MoveTarget(double? target, double pawnX, double move) => (target ?? pawnX) + move;

        /// <summary>True when the session runs the slalom control and has a human controller.</summary>
        public static bool Applies(GameSession s) => SlalomLevel.IsSlalom(s) && s.HumanController != null && !s.IsAttract;

        /// <summary>Drops every pointer (a session start, a pause, a state change).</summary>
        public void Reset()
        {
            touchId = -1;
            touchLive = false;
            dragging = false;
            dragLive = false;
            Device = SteeringDevice.None;
        }

        /// <summary>
        /// One frame. steer: steering is allowed (SteeringInput.CanSteer). hitsSelectable: true for a screen position on a
        /// button (such a press never starts a drag). Returns true when the input was deliberate this frame (the target
        /// moved, or the gate was opened).
        /// </summary>
        public bool Process(GameSession s, bool steer, Touchscreen touchscreen, Mouse mouse, Keyboard keyboard, Camera cam,
                            Func<Vector2, bool> hitsSelectable, float dt)
        {
            // Every finger down is recorded each frame (steering or not), so a touch that began during a pause or on a
            // button never becomes the dragging finger.
            downBefore.Clear();
            foreach (int id in down) downBefore.Add(id);
            down.Clear();
            var touches = touchscreen != null ? touchscreen.touches : default;
            if (touchscreen != null)
            {
                for (int i = 0; i < touches.Count; i++)
                {
                    TouchControl t = touches[i];
                    if (t.press.isPressed && t.touchId.ReadValue() != 0) down.Add(t.touchId.ReadValue());
                }
            }
            if (!steer || s == null || s.HumanController == null)
            {
                touchId = -1;
                dragging = false;
                return false;
            }

            float upp = cam != null ? UnitsPerPixel(cam.orthographicSize, cam.pixelHeight) : 0f;
            float dead = SteeringInput.InchesToPixels(DeadZoneInches, Screen.dpi);
            double move = 0.0;
            bool deliberate = false;

            // Touch: one dragging finger.
            if (touchscreen != null)
            {
                if (touchId >= 0)
                {
                    bool alive = false;
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchControl t = touches[i];
                        if (t.touchId.ReadValue() != touchId || !t.press.isPressed) continue;
                        alive = true;
                        float x = t.position.ReadValue().x;
                        if (!touchLive && Mathf.Abs(x - touchStartX) >= dead)
                        {
                            touchLive = true;
                            touchLastX = touchStartX;
                        }
                        if (touchLive)
                        {
                            move += DragMove(x - touchLastX, upp);
                            touchLastX = x;
                            deliberate = true;
                            Device = SteeringDevice.Touch;
                        }
                        break;
                    }
                    if (!alive) touchId = -1;
                }
                if (touchId < 0)
                {
                    for (int i = 0; i < touches.Count; i++)
                    {
                        TouchControl t = touches[i];
                        if (!t.press.isPressed) continue;
                        int id = t.touchId.ReadValue();
                        if (id == 0 || downBefore.Contains(id)) continue;
                        Vector2 pos = t.position.ReadValue();
                        if (hitsSelectable != null && hitsSelectable(pos)) continue;
                        touchId = id;
                        touchStartX = touchLastX = pos.x;
                        touchLive = false;
                        break;
                    }
                }
            }

            // Mouse: the same drag with the left button, while no finger drags.
            if (mouse != null && touchId < 0)
            {
                float x = mouse.position.ReadValue().x;
                if (dragging)
                {
                    if (!mouse.leftButton.isPressed) dragging = false;
                    else
                    {
                        if (!dragLive && Mathf.Abs(x - dragStartX) >= dead)
                        {
                            dragLive = true;
                            dragLastX = dragStartX;
                        }
                        if (dragLive)
                        {
                            move += DragMove(x - dragLastX, upp);
                            dragLastX = x;
                            deliberate = true;
                            Device = SteeringDevice.MouseDrag;
                        }
                    }
                }
                else if (mouse.leftButton.wasPressedThisFrame && mouse.leftButton.isPressed
                         && (hitsSelectable == null || !hitsSelectable(mouse.position.ReadValue())))
                {
                    dragging = true;
                    dragLive = false;
                    dragStartX = dragLastX = x;
                }
            }
            else if (touchId >= 0) dragging = false;

            // Keyboard: arrows, A / D and Q / D (the Q key of an AZERTY keyboard is the A key of the Input System).
            if (keyboard != null)
            {
                bool left = keyboard.leftArrowKey.isPressed || keyboard.aKey.isPressed || keyboard.qKey.isPressed;
                bool right = keyboard.rightArrowKey.isPressed || keyboard.dKey.isPressed;
                if (left != right)
                {
                    move += KeyMove(left, right, dt);
                    deliberate = true;
                    Device = SteeringDevice.Keyboard;
                }
            }

            if (!deliberate) return false;
            ExternalController c = s.HumanController;
            int h = s.HumanIndex;
            double pawnX = h >= 0 ? s.Sim.Players[h].Pos.X : 0.0;
            if (move != 0.0)
            {
                c.TargetX = MoveTarget(c.TargetX, pawnX, move);
                // Clamped at once (the simulation clamps it again every tick): a drag past a wall during the ready gate is
                // absorbed too.
                if (h >= 0) c.ClampTarget(s.Sim.View, h);
            }
            c.Desired = 0.5 * Math.PI;   // straight ahead: opens the ready gate, never steers in the slalom
            return true;
        }
    }
}
