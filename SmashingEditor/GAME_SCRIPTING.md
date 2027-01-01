# Scripting a world from game code

How to control a scene authored in SmashingEditor while the game runs: move objects, switch lights, change cameras, react to collisions.

The editor itself is covered in [README.md](./README.md). The world file format is in [world-code-format.md](../specs/smashing-editor/world-code-format.md).

## The idea in one minute

1. The editor writes a C# world file with `Settings` and `Objects`.
2. The game finds an object by its `Id` and changes its **components**.
3. Once per frame, `WorldPlayback.Sync` picks up the changes.
4. `WorldRenderer.Draw` draws the result.

```csharp
Get("crate_01").Transform.Position = new Vec3(2f, 0.5f, 0f);
Get("lamp").GetComponent<LightComponent>()!.Enabled = false;
```

**Change components, not the properties on `WorldObject`.** `obj.Position`, `obj.LightEnabled` and similar are authored starting values and are read-only at runtime. The exceptions are `obj.Visible`, `obj.RendererEnabled` and `obj.Layer`, which you can set directly.

## Setup

The game client references `SmashingEditor.World.dll`, `SmashingEditor.World.Runtime.dll` and your `GameName.World` project. This is a complete starting point. The other examples are code that goes inside this class.

```csharp
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SmashingEditor.SampleWorld; // your GameName.World namespace
using SmashingEditor.World;
using SmashingEditor.World.Runtime;
using Vec3 = System.Numerics.Vector3; // components use System.Numerics, not XNA

public class Game1 : Game
{
    private readonly GraphicsDeviceManager _graphics;
    private WorldRenderer _renderer = null!;
    private LoadedWorld _world;
    private WorldSpawn[] _spawns = [];
    private PackedLight[] _lights = [];
    private WorldObject? _camera;
    private WorldView _view;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        Window.ClientSizeChanged += (_, _) => RefreshCamera();
    }

    protected override void LoadContent()
    {
        _renderer = new WorldRenderer(GraphicsDevice, new WorldAssets(Content));
        _world = WorldProjectLoader.Load(
            new WorldSceneSource("DemoWorld", DemoWorld.Settings, DemoWorld.Objects));
        _camera = Get("main");

        // Subscribe to collision events here, before the first Sync.
        SyncWorld();
        RefreshCamera();
    }

    protected override void Update(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Your gameplay code goes here, before SyncWorld.

        SyncWorld();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        _renderer.Draw(_world, _spawns, _lights, _view.View, _view.Projection, _view.Position);
        base.Draw(gameTime);
    }

    protected override void UnloadContent()
    {
        _renderer.Dispose();
        base.UnloadContent();
    }

    private void SyncWorld()
    {
        WorldPlayback.Sync(_world, ref _spawns, ref _lights, out bool cameraDirty);
        if (cameraDirty)
        {
            RefreshCamera();
        }
    }

    private void RefreshCamera()
    {
        if (WorldCamera.TrySwitch(
                _camera, _world.Objects, GraphicsDevice.Viewport.AspectRatio, out WorldView view))
        {
            _view = view;
        }
    }

    private WorldObject Get(string id) =>
        WorldMath.Find(_world.Objects, id)
        ?? throw new InvalidOperationException($"No object '{id}' in world '{_world.Name}'.");
}
```

`Get` searches the whole list. For objects you use every frame, look them up once and keep them in a field.

## Finding objects

```csharp
WorldObject crate = Get("crate_01");

// By tag, as set in the inspector
WorldObject[] solids = _world.Objects.Where(o => o.Tags.Contains("solid")).ToArray();

// By component
WorldObject[] lamps = _world.Objects.Where(o => o.GetComponent<LightComponent>() is not null).ToArray();
```

Ids are plain strings. If you rename an object in the editor, update the id in code too; the compiler will not catch it.

## Moving, rotating and scaling

```csharp
TransformComponent t = Get("crate_01").Transform;

t.Position += new Vec3(2f, 0f, 0f) * dt;  // 2 units per second along X
t.Rotation += new Vec3(0f, 90f, 0f) * dt; // degrees: X = pitch, Y = yaw, Z = roll
t.Scale = new Vec3(1f, 2f, 1f);
```

Always assign the whole vector. `t.Position.X = 5f` does not compile, because `Position` returns a copy.

Y is up, and an unrotated object faces −Z.

**Keyboard movement:**

```csharp
KeyboardState keys = Keyboard.GetState();
Vec3 move = Vec3.Zero;
if (keys.IsKeyDown(Keys.A)) move.X -= 1f;
if (keys.IsKeyDown(Keys.D)) move.X += 1f;
if (keys.IsKeyDown(Keys.W)) move.Z -= 1f;
if (keys.IsKeyDown(Keys.S)) move.Z += 1f;

if (move != Vec3.Zero)
{
    Get("crate_01").Transform.Position += Vec3.Normalize(move) * 4f * dt;
}
```

**Turn to face a point** (for an object without a parent):

```csharp
TransformComponent self = Get("crate_01").Transform;
Vec3 to = Get("lamp").Transform.Position - self.Position;
float yaw = MathHelper.ToDegrees(MathF.Atan2(-to.X, -to.Z));
self.Rotation = new Vec3(0f, yaw, 0f);
```

### Parents

A child's `Transform` is relative to its parent, and moving the parent moves all its descendants.

```csharp
Get("lamp").Transform.Parent = "crate_01"; // attach
Get("lamp").Transform.Parent = "";         // detach

// Position in the world, with parents applied
Vector3 worldPosition = WorldMath.WorldOrigin(Get("lamp"), _world.Objects);
```

Changing `Parent` keeps the local numbers, so the object usually jumps. Set a new `Position` at the same time.

## Showing and hiding

| Code | Mesh/sprite | Its light | Its collider |
|------|-------------|-----------|--------------|
| `obj.Visible = false` | hidden | off | off |
| `obj.RendererEnabled = false` | hidden | stays on | stays on |
| `component.Enabled = false` | only that component is turned off | | |

`Visible` does **not** affect children. Hide them separately:

```csharp
foreach (WorldObject child in _world.Objects.Where(o => o.Transform.Parent == "crate_01"))
{
    child.Visible = false;
}
```

`Transform.Enabled` has no effect.

## Lights

```csharp
LightComponent light = Get("lamp").GetComponent<LightComponent>()!;

light.Enabled = !light.Enabled;       // toggle
light.Color = new Vec3(1f, 0.3f, 0.2f); // RGB, 0 to 1
light.Intensity = 2f;
light.Range = 12f;                    // point and spot
light.ShadowType = WorldShadowType.None; // None, Hard or Soft
```

**Flicker:**

```csharp
float time = (float)gameTime.TotalGameTime.TotalSeconds;
Get("lamp").GetComponent<LightComponent>()!.Intensity = 1.4f + 0.3f * MathF.Sin(time * 12f);
```

**Traffic-light style states:**

```csharp
string[] states = ["red", "yellow", "green"];
string active = states[(int)(gameTime.TotalGameTime.TotalSeconds / 2) % states.Length];
foreach (string id in states)
{
    Get(id).GetComponent<LightComponent>()!.Enabled = id == active;
}
```

- Position and direction come from the object's `Transform`. An unrotated directional or spot light points straight **down**.
- **Turning off every light does not make the scene dark.** With no active lights, the runtime uses `Settings.Lights`, and if that is empty, a default light. For darkness, keep one light enabled with `Intensity = 0f`. A little ambient light remains.
- At most 8 lights cast shadows at once. Use `WorldShadowType.None` on minor lamps.

## Cameras

Each camera is an object with a `CameraComponent`. To look through another one:

```csharp
_camera = Get("camera_2");
RefreshCamera();
```

`TrySwitch` returns false for a hidden or disabled camera, and the setup code then keeps the previous view. Setting `Main` does not switch the view by itself: your game decides which camera to use.

**Follow an object:**

```csharp
Get("main").Transform.Position = Get("crate_01").Transform.Position + new Vec3(0f, 5f, 10f);
```

**Zoom:**

```csharp
Get("main").GetComponent<CameraComponent>()!.FovDegrees = 30f;
```

`SyncWorld` refreshes the view after either change.

## Meshes, sprites and effects

```csharp
MeshComponent mesh = Get("crate_01").GetComponent<MeshComponent>()!;
mesh.Asset = "props/crate_broken"; // content name, no extension
mesh.Effect = "effects/diffuse";
mesh.Params = [new WorldEffectParam { Name = "TintColor", Value = [1f, 0.2f, 0.2f] }];

SpriteComponent sprite = Get("poster_01").GetComponent<SpriteComponent>()!;
sprite.Asset = "decals/poster_2";
sprite.Billboard = false;
Get("poster_01").Layer = 5; // higher layers draw on top
```

- Assets must be built by the game's `Content.mgcb`. If one fails to load, the game prints `World asset '...' skipped` to the console.
- Objects using the same effect share one instance. If you set a parameter such as `TintColor` on one of them, set it on **all** of them, or the value carries over.

## Collisions

Add a **Collider** (3D) or **Collider 2D** (the XZ ground plane) in the inspector. The two types never touch each other. Subscribe once, before the first `SyncWorld`:

```csharp
ColliderComponent zone = Get("zone").GetComponent<ColliderComponent>()!;
zone.OnTriggerEnter += other => Console.WriteLine($"{other.Id} entered");
zone.OnTriggerExit += other => Console.WriteLine($"{other.Id} left");
```

- If either collider has `IsTrigger`, the `OnTrigger*` events fire. Otherwise the `OnCollision*` events fire. Both have `Enter`, `Stay` (every frame) and `Exit`.
- Both objects get the event.
- `zone.CollidingObjects()` lists current contacts. Read it after `SyncWorld`, not inside an event.

### Changing the world from a collision event

You can change transforms, lights and cameras directly inside an event. The change appears on the next frame:

```csharp
Get("zone").GetComponent<ColliderComponent>()!.OnTriggerEnter += other =>
{
    if (other.Id == "player")
    {
        Get("lamp").GetComponent<LightComponent>()!.Enabled = true;
    }
};
```

### Walls

There is no physics: colliders report overlaps but do not stop anything. The simplest wall restores the last free position:

```csharp
// Field: private Vec3 _lastFree;

// In place of the SyncWorld() call in Update
SyncWorld();
WorldObject player = Get("player");
bool blocked = player.GetComponent<ColliderComponent>()!.CollidingObjects()
    .Any(o => !o.GetComponent<ColliderComponent>()!.IsTrigger);
if (blocked)
{
    player.Transform.Position = _lastFree;
}
else
{
    _lastFree = player.Transform.Position;
}
```

While pushing against a wall, the player is drawn up to one frame of movement inside it. The player must start clear of other solid colliders, including the floor. For sliding along walls, gravity or fast objects, use a physics library.

## Adding and removing objects

```csharp
// Add
WorldObject bullet = new()
{
    Id = "bullet_1",
    HasMesh = true,
    Shape = WorldMeshShape.Sphere,
    Position = new Vec3(0f, 1f, 0f),
    Scale = new Vec3(0.2f, 0.2f, 0.2f),
};
_world = _world with { Objects = [.. _world.Objects, bullet] };
_spawns = [];

// Remove
_world = _world with { Objects = _world.Objects.Where(o => o.Id != "bullet_1").ToArray() };
_spawns = [];
```

- Keep `_spawns = []`. It forces a rebuild; without it, adding one object and removing another in the same frame goes unnoticed.
- Do this in `Update` before `SyncWorld`, not inside a collision event: emptying `_spawns` there leaves that frame blank. In an event, hide the object with `Visible = false` and remove it on the next `Update`.
- Each change rebuilds everything. For bullets and effects, create a pool up front and toggle `Visible`.
- To add a component, put it in `Components` in the initializer when you create the object. One added later is not tracked for changes; for optional parts, author the component and toggle `Enabled`.

## Switching and restarting levels

World objects are static, so **changes survive a reload**. `WorldProjectLoader.Load` returns the same objects, already moved, with event handlers still attached.

For a clean restart, always load with `LoadAll`, which makes new copies:

```csharp
_world = WorldProjectLoader.LoadAll(
    [new WorldSceneSource("DemoWorld", DemoWorld.Settings, DemoWorld.Objects)]);
_spawns = [];
_lights = [];
_camera = Get("DemoWorld:main");

// Subscribe to collision events again here.
SyncWorld();
RefreshCamera();
```

- `LoadAll` prefixes ids with the scene name: `main` becomes `DemoWorld:main`. This applies to `Parent` too.
- Do not mix it with `Load` for the same world. Objects already changed through `Load` can be copied in their changed state.

Nothing here writes to the world file. Runtime changes are lost when the game closes, so save games need their own storage.

## Troubleshooting

| Problem | Likely cause |
|---------|--------------|
| Nothing changes on screen | `SyncWorld` is not called every frame, or the change is made after it |
| `obj.Position = ...` does not compile | Use `obj.Transform.Position` |
| `Vector3` type errors | Components use `System.Numerics.Vector3`. Convert to XNA with `WorldMath.ToXna` |
| A change inside a collision event is ignored | The game uses an old `SmashingEditor.World.Runtime.dll`; copy a fresh build |
| The scene stays lit with all lights off | Default lighting. Keep one light at `Intensity = 0f` |
| `GetComponent<T>()` returns null | The object has no such component; add it in the editor |
| A collision event runs twice | You subscribed twice, often after reloading with `Load` |
| The level restarts in its old state | Load with `LoadAll` |
