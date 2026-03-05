using Arch.Core;
using Shared.Components;
using Silk.NET.Input;
using System.Numerics;
using System;
using System.Linq;

namespace Engine.ECS.Systems;

public class CameraSystem : ISystem
{
    private World _world;
    private QueryDescription _cameraFollowQuery = new QueryDescription().WithAll<Camera, Transform, CameraFollow>();
    private QueryDescription _cameraQuery = new QueryDescription().WithAll<Camera, Transform>();
    private readonly QueryDescription _tankAutoCycleQuery = new QueryDescription().WithAll<Shared.Components.TankComponent, Transform, Shared.Components.Health>();

    private Matrix4x4 _viewMatrix;
    public Matrix4x4 ViewMatrix => _viewMatrix;

    private IInputContext? _input;

    // State to allow detaching from player
    public bool IsFreeCam { get; set; } = false;
    public bool IsTankMode { get; set; } = false; // Skip naval camera behaviors when in tank mode
    
    // 🗺️ Tactical Map Mode - M key toggles bird's eye overview
    public bool IsTacticalMapMode { get; set; } = false;
    private Vector3 _savedOffset = Vector3.Zero;
    private bool _mKeyWasPressed = false;
    private bool _rKeyWasPressed = false;
    
    // ⚓ Fleet Switch - 1/2 keys to switch between fleets
    private bool _key1WasPressed = false;
    private bool _key2WasPressed = false;
    
    // 🚢 Ship Cycling - Left/Right arrows to cycle through fleet ships
    private bool _leftWasPressed = false;
    private bool _rightWasPressed = false;
    private bool _tabWasPressed = false; // Tab also cycles ships
    private bool _fWasPressed = false; // F cycles aircraft ✈️
    private bool _xWasPressed = false; // X cycles submarines 🌊
    private bool _key3WasPressed = false; // 3 = Axis scouts
    private bool _key4WasPressed = false; // 4 = Allied scouts
    private int _currentFleetId = 1;
    private int _currentShipIndex = 0;
    private int _cameraFrameCount = 0;

    private float _lastScrollY = 0; // Fix: Added missing field

    public CameraSystem(World world, IInputContext? input = null)
    {
        _world = world;
        _input = input;

        // Hook Scroll Event for Delta-Based Zooming 🔭
        var mouse = _input?.Mice.FirstOrDefault();
        if (mouse != null)
        {
            mouse.Scroll += (m, s) => _scrollDelta = s.Y;
        }
    }

    private Vector2? _lastMousePos;
    private float _mouseSensitivity = 0.5f;
    private float _scrollDelta = 0;
    private Vector3? _smoothedLookTarget; // For damping rotation jitter 🕊️
    // STABILITY: Persistence for horizontal direction during vertical zooms 🛰️
    private Vector2 _lastValidHorizontalDir = new Vector2(0, -1);

    public void Update(float dt)
    {
        var keyboard = _input?.Keyboards.FirstOrDefault();
        var mouse = _input?.Mice.FirstOrDefault();

        bool cameraHandled = false;
        _world.Query(in _cameraFollowQuery, (ref Transform t, ref Camera c, ref CameraFollow follow) =>
        {
            if (cameraHandled) return; // FIX: Only one camera should follow to prevent flickering 📸✨
            cameraHandled = true;

            // AUTO-CYCLE: If followed target is dead/destroyed, cycle to next alive unit
            if (follow.Target == Entity.Null || !_world.IsAlive(follow.Target) ||
                (_world.Has<Shared.Components.Health>(follow.Target) && _world.Get<Shared.Components.Health>(follow.Target).IsDead))
            {
                if (IsTankMode)
                {
                    // Tank mode: Find next alive tank
                    Entity nextTank = Entity.Null;
                    var tankQuery = _tankAutoCycleQuery;
                    _world.Query(in tankQuery, (Entity te, ref Shared.Components.TankComponent tc, ref Shared.Components.Health h) =>
                    {
                        if (!h.IsDead && !tc.IsDestroyed && nextTank == Entity.Null)
                            nextTank = te;
                    });
                    if (nextTank != Entity.Null)
                    {
                        follow.Target = nextTank;
                        follow.PivotOffset = Vector3.Zero;
                    }
                }
                else
                {
                    CycleFleetShip(1, ref follow);
                }
            }

            if (follow.Target != Entity.Null && _world.IsAlive(follow.Target))
            {
                // ═══ NAVAL/NORMAL CAMERA MODE ═══
                {
                // 📸 CAMERA SHAKE — jolt from nearby explosions
                if (Shared.Components.BattleState.ShakeTimer > 0)
                {
                    Shared.Components.BattleState.ShakeTimer -= dt;
                    float shake = Shared.Components.BattleState.ShakeIntensity * (Shared.Components.BattleState.ShakeTimer / 0.5f);
                    t.Position += new Vector3(
                        (Random.Shared.NextSingle() - 0.5f) * shake,
                        (Random.Shared.NextSingle() - 0.5f) * shake * 0.5f,
                        (Random.Shared.NextSingle() - 0.5f) * shake);
                    if (Shared.Components.BattleState.ShakeTimer <= 0)
                    {
                        Shared.Components.BattleState.ShakeIntensity = 0;
                    }
                }
                // 1. SCROLL ZOOM 🔭
                if (mouse != null && Math.Abs(_scrollDelta) > 0.001f)
                {
                    float dist = follow.Offset.Length();
                    float zoomFactor = 1.0f - (_scrollDelta * 0.05f); 
                    float nextDist = Math.Clamp(dist * zoomFactor, 50f, 6000f); // 8km map — cap zoom height
                    if (IsTankMode)
                    {
                        // TANK MODE: Scale offset uniformly (preserve direction)
                        if (dist > 0.1f)
                            follow.Offset = Vector3.Normalize(follow.Offset) * nextDist;
                    }
                    else
                    {
                        // NAVAL MODE: 45° angle with horizontal direction tracking
                        float pitchRad = 45f * (MathF.PI / 180f);
                        Vector2 horizontalPart = new Vector2(follow.Offset.X, follow.Offset.Z);
                        if (horizontalPart.Length() > 0.1f)
                            _lastValidHorizontalDir = Vector2.Normalize(horizontalPart);
                        Vector2 horizontalDir = _lastValidHorizontalDir;

                        if (IsTacticalMapMode)
                        {
                            follow.Offset = new Vector3(0, nextDist, 0);
                        }
                        else
                        {
                            float nextHeight = nextDist * MathF.Sin(pitchRad);
                            float nextRadius = nextDist * MathF.Cos(pitchRad);
                            follow.Offset = new Vector3(
                                horizontalDir.X * nextRadius, nextHeight, horizontalDir.Y * nextRadius);
                        }
                    }
                }

                // 1a. RIGHT-CLICK ORBIT 🎮 (Tank Mode — orbit around followed tank)
                if (IsTankMode && mouse != null && mouse.IsButtonPressed(MouseButton.Right))
                {
                    if (_lastMousePos != null)
                    {
                        float dx = mouse.Position.X - _lastMousePos.Value.X;
                        float dy = mouse.Position.Y - _lastMousePos.Value.Y;
                        
                        // Horizontal drag → rotate offset around Y axis
                        if (MathF.Abs(dx) > 0.5f)
                        {
                            float orbitAngle = -dx * 0.005f;
                            float cosA = MathF.Cos(orbitAngle);
                            float sinA = MathF.Sin(orbitAngle);
                            float newX = follow.Offset.X * cosA - follow.Offset.Z * sinA;
                            float newZ = follow.Offset.X * sinA + follow.Offset.Z * cosA;
                            follow.Offset = new Vector3(newX, follow.Offset.Y, newZ);
                        }
                        
                        // Vertical drag → adjust elevation (clamp 10-80°)
                        if (MathF.Abs(dy) > 0.5f)
                        {
                            float dist = follow.Offset.Length();
                            float currentPitch = MathF.Asin(Math.Clamp(follow.Offset.Y / dist, -1f, 1f));
                            float newPitch = Math.Clamp(currentPitch + dy * 0.003f, 10f * MathF.PI / 180f, 80f * MathF.PI / 180f);
                            float horizontalDist = dist * MathF.Cos(newPitch);
                            float verticalDist = dist * MathF.Sin(newPitch);
                            float hAngle = MathF.Atan2(follow.Offset.Z, follow.Offset.X);
                            follow.Offset = new Vector3(MathF.Cos(hAngle) * horizontalDist, verticalDist, MathF.Sin(hAngle) * horizontalDist);
                        }
                    }
                }

                if (!IsTankMode)
                {
                    // 1b. AUTO-FOLLOW YAW ROTATION 🛰️ (Naval Chase Camera — ships only)
                    var targetTrans = _world.Has<Transform>(follow.Target) ? _world.Get<Transform>(follow.Target) : default;
                    if (targetTrans.Scale != Vector3.Zero)
                    {
                        Vector3 targetForward = Vector3.Transform(Vector3.UnitZ, targetTrans.Rotation);
                        Vector2 shipDir = Vector2.Normalize(new Vector2(targetForward.X, targetForward.Z));
                        if (shipDir.LengthSquared() > 0.01f)
                        {
                            Vector2 desiredDir = -shipDir;
                            _lastValidHorizontalDir = Vector2.Lerp(_lastValidHorizontalDir, desiredDir, dt * 0.3f);
                            if (_lastValidHorizontalDir.LengthSquared() > 0)
                                _lastValidHorizontalDir = Vector2.Normalize(_lastValidHorizontalDir);
                        }
                    }
                }

                // 🗺️ M KEY TACTICAL MAP TOGGLE
                if (keyboard != null && !IsTankMode)
                {

                    bool mPressed = keyboard.IsKeyPressed(Key.M);
                    if (mPressed && !_mKeyWasPressed)
                    {
                        IsTacticalMapMode = !IsTacticalMapMode;
                        if (IsTacticalMapMode)
                        {
                            // Save current offset and zoom way out to see the WHOLE theater 🗺️
                            _savedOffset = follow.Offset;
                            follow.Offset = new Vector3(0, 25000, 0); // 25k height covers 20k map
                            c.Pitch = -85f; // Look straight down
                            // Removed: Console camera log (perf)
                        }
                        else
                        {
                            // Restore saved offset
                            follow.Offset = _savedOffset.LengthSquared() > 0 ? _savedOffset : new Vector3(0, 500, -800);
                            // Removed: Console camera log (perf)
                        }
                    }
                    _mKeyWasPressed = mPressed;

                    // 🔄 R KEY — RESTART BATTLE
                    bool rPressed = keyboard.IsKeyPressed(Key.R);
                    if (rPressed && !_rKeyWasPressed)
                    {
                        GameEngine.Instance?.TriggerReset();
                    }
                    _rKeyWasPressed = rPressed;
                    
                    // ⚓ 1/2 KEYS - SWITCH CAMERA TARGET (RPG players or Fleet flagships)
                    bool key1Pressed = keyboard.IsKeyPressed(Key.Number1);
                    bool key2Pressed = keyboard.IsKeyPressed(Key.Number2);
                    
                    if (key1Pressed && !_key1WasPressed)
                    {
                        // Try RPG player first, then fleet flagship
                        if (!SwitchToPlayer(1, ref follow))
                            SwitchToFleetFlagship(1, ref follow);
                    }
                    if (key2Pressed && !_key2WasPressed)
                    {
                        if (!SwitchToPlayer(2, ref follow))
                            SwitchToFleetFlagship(3, ref follow);
                    }
                    _key1WasPressed = key1Pressed;
                    _key2WasPressed = key2Pressed;
                    
                    // 🚢 LEFT/RIGHT ARROWS - CYCLE THROUGH FLEET SHIPS
                    bool leftPressed = keyboard.IsKeyPressed(Key.Left);
                    bool rightPressed = keyboard.IsKeyPressed(Key.Right);
                    bool tabPressed = keyboard.IsKeyPressed(Key.Tab);
                    
                    if ((leftPressed && !_leftWasPressed) || (rightPressed && !_rightWasPressed) || (tabPressed && !_tabWasPressed))
                    {
                        int direction = leftPressed ? -1 : 1; // Tab and Right = next, Left = prev
                        // Removed: Console camera log (perf)
                        CycleFleetShip(direction, ref follow);
                    }
                    _leftWasPressed = leftPressed;
                    _rightWasPressed = rightPressed;
                    _tabWasPressed = tabPressed;
                    
                    // ✈️ F KEY - CYCLE THROUGH AIRCRAFT
                    bool fPressed = keyboard.IsKeyPressed(Key.F);
                    if (fPressed && !_fWasPressed)
                    {
                        CycleAircraft(1, ref follow);
                    }
                    _fWasPressed = fPressed;
                    
                    // 🌊 X KEY - CYCLE THROUGH SUBMARINES
                    bool xPressed = keyboard.IsKeyPressed(Key.X);
                    if (xPressed && !_xWasPressed)
                    {
                        CycleSubmarine(1, ref follow);
                    }
                    _xWasPressed = xPressed;
                }

                // 🎖️ TANK MODE: Tab/Arrow cycling + 1/2 team switching
                if (IsTankMode && keyboard != null)
                {
                    bool tabPressed = keyboard.IsKeyPressed(Key.Tab);
                    bool leftPressed = keyboard.IsKeyPressed(Key.Left);
                    bool rightPressed = keyboard.IsKeyPressed(Key.Right);
                    
                    if ((tabPressed && !_tabWasPressed) || (rightPressed && !_rightWasPressed) || (leftPressed && !_leftWasPressed))
                    {
                        int direction = leftPressed ? -1 : 1;
                        // Stay within current team: detect followed tank's faction
                        FactionType? currentFaction = null;
                        if (follow.Target != Entity.Null && _world.IsAlive(follow.Target) && _world.Has<Shared.Components.Faction>(follow.Target))
                            currentFaction = _world.Get<Shared.Components.Faction>(follow.Target).Type;
                        CycleTank(direction, ref follow, currentFaction);
                    }
                    _tabWasPressed = tabPressed;
                    _leftWasPressed = leftPressed;
                    _rightWasPressed = rightPressed;
                    
                    // 1/2 KEYS: Switch team
                    bool key1Pressed = keyboard.IsKeyPressed(Key.Number1);
                    bool key2Pressed = keyboard.IsKeyPressed(Key.Number2);
                    if (key1Pressed && !_key1WasPressed)
                        CycleTank(1, ref follow, FactionType.Red);   // Axis
                    if (key2Pressed && !_key2WasPressed)
                        CycleTank(1, ref follow, FactionType.Blue);  // Allies
                    _key1WasPressed = key1Pressed;
                    _key2WasPressed = key2Pressed;
                    
                    // 3/4 KEYS: Switch to scouts
                    bool key3Pressed = keyboard.IsKeyPressed(Key.Number3);
                    bool key4Pressed = keyboard.IsKeyPressed(Key.Number4);
                    if (key3Pressed && !_key3WasPressed)
                        CycleScout(1, ref follow, FactionType.Red);   // Axis scouts
                    if (key4Pressed && !_key4WasPressed)
                        CycleScout(1, ref follow, FactionType.Blue);  // Allied scouts
                    _key3WasPressed = key3Pressed;
                    _key4WasPressed = key4Pressed;
                }

                if (!IsTacticalMapMode && !IsTankMode)
                {
                    // NAVAL BATTLE VIEW 🚢 - 45° angle (ships only, NOT tanks)
                    // SMOOTH LERP to prevent stutter (was hard-snapping every frame)
                    float currentDist = follow.Offset.Length();
                    float pitchDeg = 45.0f; 
                    float rigidPitchRad = pitchDeg * (MathF.PI / 180f);
                    float targetHeight = currentDist * MathF.Sin(rigidPitchRad);
                    float targetRadius = currentDist * MathF.Cos(rigidPitchRad);
                    Vector2 hDir = _lastValidHorizontalDir;
                    var desiredOffset = new Vector3(hDir.X * targetRadius, targetHeight, hDir.Y * targetRadius);
                    float clampedDt2 = Math.Clamp(dt, 0.001f, 0.05f);
                    follow.Offset = Vector3.Lerp(follow.Offset, desiredOffset, 1.0f - MathF.Exp(-2.0f * clampedDt2));
                }

                var targetTransform = _world.Get<Transform>(follow.Target);
                var idealPos = targetTransform.Position + follow.Offset;
                
                // --- 2. SMOOTH STRING-DRAG FOLLOW 🕊️🛰️ ---
                // Ideal position is Target + PivotOffset + ViewingOffset
                var lookAtTarget = targetTransform.Position + follow.PivotOffset;
                var idealCameraPos = lookAtTarget + follow.Offset;
                
                if (IsTankMode)
                {
                    // TANK MODE: Direct follow — no soft lerp to prevent shake/drift accumulation
                    t.Position = idealCameraPos;
                    
                    // HARD Y-FLOOR CLAMP: Never let camera below Y=10 🛡️
                    if (t.Position.Y < 10f)
                        t.Position = new Vector3(t.Position.X, Math.Max(follow.Offset.Y, 10f), t.Position.Z);
                    
                    // DIAGNOSTIC: Trace camera sinking root cause
                    if (_cameraFrameCount % 120 == 0)
                        // Removed: Console camera log (perf)
                    _cameraFrameCount++;
                }
                else
                {
                    // NAVAL MODE: Smooth string-drag follow for cinematic ship tracking
                    float followSpeed = follow.SmoothSpeed > 0 ? follow.SmoothSpeed : 2.0f;
                    float clampedDt = Math.Clamp(dt, 0.001f, 0.05f);
                    float smoothAlpha = 1.0f - MathF.Exp(-followSpeed * clampedDt);
                    t.Position = Vector3.Lerp(t.Position, idealCameraPos, smoothAlpha);
                }

                // Auto-look at the panned pivot point
                if (!IsFreeCam) 
                {
                    if (_smoothedLookTarget == null) _smoothedLookTarget = lookAtTarget;
                    _smoothedLookTarget = Vector3.Lerp(_smoothedLookTarget.Value, lookAtTarget, 5.0f * Math.Clamp(dt, 0.001f, 0.05f));

                    Vector3 lookDir = _smoothedLookTarget.Value - t.Position;
                    if (lookDir.LengthSquared() > 0.001f)
                    {
                        lookDir = Vector3.Normalize(lookDir);
                        c.Yaw = MathF.Atan2(lookDir.Z, lookDir.X) * (180f / MathF.PI);
                        
                        // NaN Guard: Asin needs range [-1, 1] 🛡️
                        float pitchVal = Math.Clamp(lookDir.Y, -1.0f, 1.0f);
                        c.Pitch = MathF.Asin(pitchVal) * (180f / MathF.PI);
                    }
                }

                // --- 3. GODDESS-VIEW PANNING (WASD) 🛰️ ---
                // Pan view while keeping follow target lock (Naval only — tanks don't pan)
                if (!IsFreeCam && !IsTankMode && keyboard != null)
                {
                    float goddessSpeed = 500.0f * dt; // Fast pan for large maritime map
                    float distScale = follow.Offset.Length() / 100.0f;
                    goddessSpeed *= Math.Clamp(distScale, 1.0f, 10.0f);

                    Vector3 panAction = Vector3.Zero;
                    Vector3 currentForward = Vector3.Transform(Vector3.UnitZ, t.Rotation);
                    Vector3 currentRight = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, currentForward));
                    Vector3 planarForward = Vector3.Normalize(new Vector3(currentForward.X, 0, currentForward.Z));

                    if (keyboard.IsKeyPressed(Key.W)) panAction += planarForward * goddessSpeed;
                    if (keyboard.IsKeyPressed(Key.S)) panAction -= planarForward * goddessSpeed;
                    if (keyboard.IsKeyPressed(Key.A)) panAction -= currentRight * goddessSpeed;
                    if (keyboard.IsKeyPressed(Key.D)) panAction += currentRight * goddessSpeed;

                    if (panAction.LengthSquared() > 0.001f)
                    {
                        follow.PivotOffset += panAction; // Pan without breaking follow
                        float maxPan = 5000f; 
                        follow.PivotOffset.X = Math.Clamp(follow.PivotOffset.X, -maxPan, maxPan);
                        follow.PivotOffset.Z = Math.Clamp(follow.PivotOffset.Z, -maxPan, maxPan);
                    }
                }
                } // end else (naval mode)
            }
        });

        bool matrixHandled = false; 
        _world.Query(in _cameraQuery, (ref Transform t, ref Camera c) =>
        {
            if (matrixHandled) return; 
            matrixHandled = true;
            
            float deltaX = 0, deltaY = 0;
            if (mouse != null)
            {
                if (_lastMousePos == null) _lastMousePos = mouse.Position;
                deltaX = mouse.Position.X - _lastMousePos.Value.X;
                deltaY = mouse.Position.Y - _lastMousePos.Value.Y;
                _lastMousePos = mouse.Position;

                if (mouse.IsButtonPressed(MouseButton.Right))
                    mouse.Cursor.CursorMode = CursorMode.Disabled;
                if (mouse.IsButtonPressed(MouseButton.Left))
                    mouse.Cursor.CursorMode = CursorMode.Normal;

                _scrollDelta = 0; 
            }
            
            _scrollDelta = 0; // Consumption 🧪

            // Direction calculation
            var yawRad = c.Yaw * (MathF.PI / 180f);
            var pitchRad = c.Pitch * (MathF.PI / 180f);

            Vector3 direction;
            direction.X = MathF.Cos(yawRad) * MathF.Cos(pitchRad);
            direction.Y = MathF.Sin(pitchRad);
            direction.Z = MathF.Sin(yawRad) * MathF.Cos(pitchRad);
            
            var forward = Vector3.Normalize(direction);
            var right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitY));
            
            if (keyboard != null)
            {
                float speed = 30.0f * dt; 

                if (IsFreeCam)
                {
                    if (mouse != null && mouse.Cursor.CursorMode == CursorMode.Disabled)
                    {
                        c.Yaw += deltaX * _mouseSensitivity;
                        c.Pitch -= deltaY * _mouseSensitivity;
                        c.Pitch = Math.Clamp(c.Pitch, -89f, 89f);
                    }

                    if (keyboard.IsKeyPressed(Key.W)) t.Position += forward * speed;
                    if (keyboard.IsKeyPressed(Key.S)) t.Position -= forward * speed;
                    if (keyboard.IsKeyPressed(Key.A)) t.Position -= right * speed;
                    if (keyboard.IsKeyPressed(Key.D)) t.Position += right * speed;
                    
                    // WASD FIX: Ensure Y movement is possible even with rigid pitch 🎮
                    if (keyboard.IsKeyPressed(Key.Q)) t.Position += Vector3.UnitY * speed;
                    if (keyboard.IsKeyPressed(Key.E)) t.Position -= Vector3.UnitY * speed;
                }
            }

            // 3. MATRICES (Always update)
            var yawRad_ = c.Yaw * (MathF.PI / 180f);
            var pitchRad_ = c.Pitch * (MathF.PI / 180f);
            Vector3 dir;
            dir.X = MathF.Cos(yawRad_) * MathF.Cos(pitchRad_);
            dir.Y = MathF.Sin(pitchRad_);
            dir.Z = MathF.Sin(yawRad_) * MathF.Cos(pitchRad_);
            var fwd = Vector3.Normalize(dir);

            c.ViewMatrix = Matrix4x4.CreateLookAt(t.Position, t.Position + fwd, Vector3.UnitY);
            _viewMatrix = c.ViewMatrix; 

            // AUTO-INIT PROJECTION: If Projection is invalid (e.g. Identity/Zeros), init it! 🛡️⚡
            if (c.ProjectionMatrix.M11 == 0 || c.ProjectionMatrix == Matrix4x4.Identity)
            {
                c.ProjectionMatrix = Matrix4x4.CreatePerspectiveFieldOfView(
                    60f * (MathF.PI / 180f), 1.777f, 10.0f, 250000f); // Naval: near=10 far=250k (no Z-fight)
                // Removed: Console camera log (perf)
            }
        });
    }

    public void UpdateMatrices(int width, int height)
    {
        if (width <= 0 || height <= 0) return;
        float aspectRatio = (float)width / (float)height;
        if (float.IsNaN(aspectRatio)) aspectRatio = 1.777f;

        _world.Query(in _cameraQuery, (ref Transform t, ref Camera c) =>
        {
            // Projection Matrix (Standard)
            c.ProjectionMatrix = Matrix4x4.CreatePerspectiveFieldOfView(
                Math.Clamp(c.FieldOfView, 10f, 160f) * (MathF.PI / 180f),
                aspectRatio, c.NearPlane > 0 ? c.NearPlane : 10.0f, c.FarPlane > 0 ? c.FarPlane : 250000.0f
            );
        });
    }

    
    /// <summary>
    /// Switch camera to follow a specific RPG player by PlayerId (0=RED, 1=BLUE).
    /// Returns true if player found and targeted.
    /// </summary>
        private bool SwitchToPlayer(int playerId, ref CameraFollow follow)
        {
            Entity target = Entity.Null;
            var playerQuery = new QueryDescription().WithAll<Player, Transform>();
            _world.Query(in playerQuery, (Entity e, ref Player p, ref Transform t) =>
            {
                if (p.PlayerId == playerId)
                    target = e;
            });

            if (target != Entity.Null && _world.IsAlive(target))
            {
                follow.Target = target;
                follow.PivotOffset = Vector3.Zero;
                follow.Offset = new Vector3(0, 40, -40); // Diablo-style overhead
                Console.WriteLine($"[Camera] Following Player {playerId} ({(playerId == 0 ? "RED" : "BLUE")})");
                return true;
            }
            return false;
        }

    /// <summary>
    /// Switch camera to follow the flagship of the specified fleet.
    /// Uses ShipComponent to find the flagship entity.
    /// </summary>
        private void SwitchToFleetFlagship(int fleetId, ref CameraFollow follow)
        {
            Entity newTarget = Entity.Null;
            
            // Query for ShipComponent with matching FleetId and Flagship role
            var shipQuery = new QueryDescription().WithAll<Shared.Components.ShipComponent, Transform>();
            _world.Query(in shipQuery, (Entity e, ref Shared.Components.ShipComponent ship, ref Transform t) =>
            {
                if (ship.FleetId == fleetId && ship.Role == Shared.Components.ShipRole.Flagship)
                {
                    newTarget = e;
                }
            });
            
            if (newTarget != Entity.Null && _world.IsAlive(newTarget))
            {
                follow.Target = newTarget;
                follow.PivotOffset = Vector3.Zero; // Reset any previous panning
                
                // Context Check: Set offset based on Fleet facing direction
                // Naval battle view — 45° angle, pulled back to see formation
                if (FleetHelper.IsRedSide(fleetId)) follow.Offset = new Vector3(0, 800, -500);
                else follow.Offset = new Vector3(0, 800, 500);

                // Removed: Console camera log (perf)
                _currentFleetId = fleetId;
                _currentShipIndex = 0;
            }
            else
            {
                // Removed: Console camera log (perf)
            }
        }

        /// <summary>
        /// Cycle through ships AND aircraft in the current fleet. Direction: +1 = next, -1 = previous.
        /// </summary>
        private void CycleFleetShip(int direction, ref CameraFollow follow)
        {
            var units = new System.Collections.Generic.List<Entity>();
            
            // Add ships
            var shipQuery = new QueryDescription().WithAll<Shared.Components.ShipComponent, Transform, Shared.Components.Health>();
            _world.Query(in shipQuery, (Entity e, ref Shared.Components.ShipComponent ship, ref Shared.Components.Health h) =>
            {
                if (FleetHelper.IsAllied(ship.FleetId, _currentFleetId) && !h.IsDead)
                    units.Add(e);
            });
            int shipCount = units.Count;

            // Add aircraft
            var acQuery = new QueryDescription().WithAll<Shared.Components.AircraftComponent, Transform, Shared.Components.Health>();
            _world.Query(in acQuery, (Entity e, ref Shared.Components.AircraftComponent ac, ref Shared.Components.Health h) =>
            {
                if (FleetHelper.IsAllied(ac.FleetId, _currentFleetId) && !h.IsDead)
                    units.Add(e);
            });

            if (units.Count == 0) return;

            // Sort by entity ID for stable ordering across frames
            units.Sort((a, b) => a.Id.CompareTo(b.Id));

            // Find current target's index in the sorted list
            int currentIdx = -1;
            if (follow.Target != Entity.Null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    if (units[i].Id == follow.Target.Id)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }

            // Advance from current position
            int nextIdx;
            if (currentIdx >= 0)
                nextIdx = ((currentIdx + direction) % units.Count + units.Count) % units.Count;
            else
                nextIdx = 0;
            
            _currentShipIndex = nextIdx;
            var target = units[nextIdx];

            follow.Target = target;
            follow.PivotOffset = Vector3.Zero;

            // Log what we're following
            if (_world.Has<Shared.Components.ShipComponent>(target))
            {
                var shipComp = _world.Get<Shared.Components.ShipComponent>(target);
                // Removed: Console camera log (perf)
            }
            else if (_world.Has<Shared.Components.AircraftComponent>(target))
            {
                var ac = _world.Get<Shared.Components.AircraftComponent>(target);
                string acType = ac.IsFighter ? "Corsair Fighter" : (ac.IsTorpedoBomber ? "Torpedo Bomber" : "Dive Bomber");
                // Removed: Console camera log (perf)
            }
        }

        /// <summary>
        /// Cycle through aircraft only in the current fleet side. Direction: +1 = next, -1 = previous.
        /// </summary>
        private void CycleAircraft(int direction, ref CameraFollow follow)
        {
            var aircraft = new System.Collections.Generic.List<Entity>();
            
            var acQuery = new QueryDescription().WithAll<Shared.Components.AircraftComponent, Transform, Shared.Components.Health>();
            _world.Query(in acQuery, (Entity e, ref Shared.Components.AircraftComponent ac, ref Shared.Components.Health h) =>
            {
                if (FleetHelper.IsAllied(ac.FleetId, _currentFleetId) && !h.IsDead)
                    aircraft.Add(e);
            });

            if (aircraft.Count == 0)
            {
                // Removed: Console camera log (perf)
                return;
            }

            // Sort by entity ID for stable ordering
            aircraft.Sort((a, b) => a.Id.CompareTo(b.Id));

            // Find current target's index
            int currentIdx = -1;
            if (follow.Target != Entity.Null)
            {
                for (int i = 0; i < aircraft.Count; i++)
                {
                    if (aircraft[i].Id == follow.Target.Id)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }

            int nextIdx;
            if (currentIdx >= 0)
                nextIdx = ((currentIdx + direction) % aircraft.Count + aircraft.Count) % aircraft.Count;
            else
                nextIdx = 0;

            var target = aircraft[nextIdx];
            follow.Target = target;
            follow.PivotOffset = Vector3.Zero;

            var ac2 = _world.Get<Shared.Components.AircraftComponent>(target);
            string acLabel = ac2.IsScout ? "Catalina Scout" : ac2.IsFighter ? "Corsair Fighter" : (ac2.IsTorpedoBomber ? "Torpedo Bomber" : "Dive Bomber");
            // Removed: Console camera log (perf)
        }

        /// <summary>
        /// 🌊 Cycle through submarines only. Press X to follow each sub.
        /// </summary>
        private void CycleSubmarine(int direction, ref CameraFollow follow)
        {
            var subs = new System.Collections.Generic.List<Entity>();
            
            var subQuery = new QueryDescription().WithAll<ShipComponent, Transform, Shared.Components.Health>();
            _world.Query(in subQuery, (Entity e, ref ShipComponent ship, ref Shared.Components.Health h) =>
            {
                if (ship.Type == ShipType.Submarine && !h.IsDead && !ship.IsSinking)
                    subs.Add(e);
            });

            if (subs.Count == 0) return;

            subs.Sort((a, b) => a.Id.CompareTo(b.Id));

            int currentIdx = -1;
            if (follow.Target != Entity.Null)
            {
                for (int i = 0; i < subs.Count; i++)
                {
                    if (subs[i].Id == follow.Target.Id)
                    {
                        currentIdx = i;
                        break;
                    }
                }
            }

            int nextIdx = currentIdx >= 0
                ? ((currentIdx + direction) % subs.Count + subs.Count) % subs.Count
                : 0;

            follow.Target = subs[nextIdx];
            follow.PivotOffset = Vector3.Zero;
            
            var sub = _world.Get<ShipComponent>(subs[nextIdx]);
            string label = FleetHelper.GetFleetLabel(sub.FleetId);
            BattleLog.Add($"🌊 Following {label} Submarine ({sub.SubState})", BattleLogType.Status);
        }

    /// <summary>
    /// Cycle camera through alive tanks. Direction: +1 = next, -1 = previous.
    /// </summary>
    private void CycleTank(int direction, ref CameraFollow follow)
    {
        CycleTank(direction, ref follow, null);
    }
    
    private void CycleTank(int direction, ref CameraFollow follow, FactionType? factionFilter)
    {
        var tanks = new System.Collections.Generic.List<Entity>();
        var tankQuery = new QueryDescription().WithAll<Shared.Components.TankComponent, Transform, Shared.Components.Health, Shared.Components.Faction>();
        _world.Query(in tankQuery, (Entity e, ref Shared.Components.TankComponent tc, ref Shared.Components.Health h, ref Shared.Components.Faction f) =>
        {
            if (!h.IsDead && !tc.IsDestroyed && !tc.IsScout && !tc.IsInfantry && (factionFilter == null || f.Type == factionFilter.Value))
                tanks.Add(e);
        });

        if (tanks.Count == 0) return;

        int currentIdx = tanks.IndexOf(follow.Target);
        int nextIdx = currentIdx < 0 ? 0 : (currentIdx + direction + tanks.Count) % tanks.Count;
        
        follow.Target = tanks[nextIdx];
        follow.PivotOffset = Vector3.Zero;

        // Snap camera behind the tank's facing direction
        if (_world.Has<Transform>(tanks[nextIdx]))
        {
            var tankTransform = _world.Get<Transform>(tanks[nextIdx]);
            var rot = tankTransform.Rotation;
            float yaw = MathF.Atan2(2.0f * (rot.W * rot.Y + rot.X * rot.Z),
                                    1.0f - 2.0f * (rot.Y * rot.Y + rot.X * rot.X));
            
            // Position camera behind the tank (opposite of forward direction)
            float behindDist = 600f;   // Far enough to see enemies at gun range
            float heightOffset = 500f;  // High enough for strategic overview
            float behindX = -MathF.Sin(yaw) * behindDist;
            float behindZ = -MathF.Cos(yaw) * behindDist;
            follow.Offset = new Vector3(behindX, heightOffset, behindZ);
        }

        var tank = _world.Get<Shared.Components.TankComponent>(tanks[nextIdx]);
        string factionName = factionFilter == FactionType.Red ? "AXIS" : factionFilter == FactionType.Blue ? "ALLIES" : "ALL";
        // Removed: Console camera log (perf)
    }

    /// <summary>
    /// Cycle camera through alive scout vehicles for a specific faction.
    /// Key 3 = Axis scouts, Key 4 = Allied scouts.
    /// </summary>
    private void CycleScout(int direction, ref CameraFollow follow, FactionType faction)
    {
        var scouts = new System.Collections.Generic.List<Entity>();
        var scoutQuery = new QueryDescription().WithAll<Shared.Components.TankComponent, Transform, Shared.Components.Health, Shared.Components.Faction>();
        _world.Query(in scoutQuery, (Entity e, ref Shared.Components.TankComponent tc, ref Shared.Components.Health h, ref Shared.Components.Faction f) =>
        {
            if (!h.IsDead && !tc.IsDestroyed && tc.IsScout && f.Type == faction)
                scouts.Add(e);
        });

        if (scouts.Count == 0)
        {
            string fName = faction == FactionType.Red ? "Axis" : "Allied";
            // Removed: Console camera log (perf)
            return;
        }

        int currentIdx = scouts.IndexOf(follow.Target);
        int nextIdx = currentIdx < 0 ? 0 : (currentIdx + direction + scouts.Count) % scouts.Count;
        
        follow.Target = scouts[nextIdx];
        follow.PivotOffset = Vector3.Zero;
        follow.Offset = new Vector3(-20, 120, -50); // Close scout view

        var scout = _world.Get<Shared.Components.TankComponent>(scouts[nextIdx]);
        string factionName = faction == FactionType.Red ? "AXIS" : "ALLIES";
        // Removed: Console camera log (perf)
    }


}
