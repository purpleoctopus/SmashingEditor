# Керування світом з коду гри

Як керувати сценою, створеною в SmashingEditor, під час роботи гри: рухати об'єкти, перемикати світло, змінювати камери, реагувати на колізії.

Англійська версія: [GAME_SCRIPTING.md](./GAME_SCRIPTING.md). Сам редактор описано в [README.md](./README.md), а формат файлу світу — у [world-code-format.md](../specs/smashing-editor/world-code-format.md).

## Головне за хвилину

1. Редактор записує C#-файл світу з `Settings` та `Objects`.
2. Гра знаходить об'єкт за його `Id` і змінює його **компоненти**.
3. Раз на кадр `WorldPlayback.Sync` підхоплює зміни.
4. `WorldRenderer.Draw` малює результат.

```csharp
Get("crate_01").Transform.Position = new Vec3(2f, 0.5f, 0f);
Get("lamp").GetComponent<LightComponent>()!.Enabled = false;
```

**Змінюйте компоненти, а не властивості `WorldObject`.** `obj.Position`, `obj.LightEnabled` та подібні — це початкові значення з редактора, під час гри вони доступні лише для читання. Винятки: `obj.Visible`, `obj.RendererEnabled` та `obj.Layer` можна змінювати напряму.

## Підготовка

Клієнт гри посилається на `SmashingEditor.World.dll`, `SmashingEditor.World.Runtime.dll` і ваш проєкт `GameName.World`. Нижче повний стартовий каркас. Решта прикладів — це код, який вставляється в цей клас.

```csharp
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using SmashingEditor.SampleWorld; // простір імен вашого GameName.World
using SmashingEditor.World;
using SmashingEditor.World.Runtime;
using Vec3 = System.Numerics.Vector3; // компоненти використовують System.Numerics, а не XNA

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

        // Тут підписуйтеся на події колізій, до першого Sync.
        SyncWorld();
        RefreshCamera();
    }

    protected override void Update(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;

        // Тут ваш ігровий код, до SyncWorld.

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

`Get` щоразу переглядає весь список. Об'єкти, потрібні кожного кадру, знайдіть один раз і збережіть у полі.

## Пошук об'єктів

```csharp
WorldObject crate = Get("crate_01");

// За тегом, заданим в інспекторі
WorldObject[] solids = _world.Objects.Where(o => o.Tags.Contains("solid")).ToArray();

// За компонентом
WorldObject[] lamps = _world.Objects.Where(o => o.GetComponent<LightComponent>() is not null).ToArray();
```

Id — це звичайні рядки. Якщо перейменували об'єкт у редакторі, оновіть id і в коді: компілятор цього не помітить.

## Рух, обертання й масштаб

```csharp
TransformComponent t = Get("crate_01").Transform;

t.Position += new Vec3(2f, 0f, 0f) * dt;  // 2 одиниці за секунду вздовж X
t.Rotation += new Vec3(0f, 90f, 0f) * dt; // градуси: X = нахил, Y = поворот, Z = крен
t.Scale = new Vec3(1f, 2f, 1f);
```

Завжди присвоюйте вектор цілком. `t.Position.X = 5f` не скомпілюється, бо `Position` повертає копію.

Вісь Y спрямована вгору, а об'єкт без повороту дивиться в бік −Z.

**Рух з клавіатури:**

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

**Повернути об'єкт до точки** (якщо в нього немає батьківського об'єкта):

```csharp
TransformComponent self = Get("crate_01").Transform;
Vec3 to = Get("lamp").Transform.Position - self.Position;
float yaw = MathHelper.ToDegrees(MathF.Atan2(-to.X, -to.Z));
self.Rotation = new Vec3(0f, yaw, 0f);
```

### Батьківські об'єкти

`Transform` дочірнього об'єкта задано відносно батьківського. Коли рухається батьківський, рухаються й усі його нащадки.

```csharp
Get("lamp").Transform.Parent = "crate_01"; // прив'язати
Get("lamp").Transform.Parent = "";         // відв'язати

// Позиція у світі з урахуванням батьківських об'єктів
Vector3 worldPosition = WorldMath.WorldOrigin(Get("lamp"), _world.Objects);
```

Зміна `Parent` зберігає локальні числа, тому об'єкт зазвичай «стрибає». Одразу задайте й нову `Position`.

## Показати й сховати

| Код | Меш або спрайт | Його світло | Його колайдер |
|-----|----------------|-------------|---------------|
| `obj.Visible = false` | сховано | вимкнено | вимкнено |
| `obj.RendererEnabled = false` | сховано | працює | працює |
| `component.Enabled = false` | вимикається лише цей компонент | | |

`Visible` **не** впливає на дочірні об'єкти. Їх треба ховати окремо:

```csharp
foreach (WorldObject child in _world.Objects.Where(o => o.Transform.Parent == "crate_01"))
{
    child.Visible = false;
}
```

`Transform.Enabled` ні на що не впливає.

## Світло

```csharp
LightComponent light = Get("lamp").GetComponent<LightComponent>()!;

light.Enabled = !light.Enabled;       // перемкнути
light.Color = new Vec3(1f, 0.3f, 0.2f); // RGB, від 0 до 1
light.Intensity = 2f;
light.Range = 12f;                    // для point і spot
light.ShadowType = WorldShadowType.None; // None, Hard або Soft
```

**Мерехтіння:**

```csharp
float time = (float)gameTime.TotalGameTime.TotalSeconds;
Get("lamp").GetComponent<LightComponent>()!.Intensity = 1.4f + 0.3f * MathF.Sin(time * 12f);
```

**Перемикання станів, як у світлофора:**

```csharp
string[] states = ["red", "yellow", "green"];
string active = states[(int)(gameTime.TotalGameTime.TotalSeconds / 2) % states.Length];
foreach (string id in states)
{
    Get(id).GetComponent<LightComponent>()!.Enabled = id == active;
}
```

- Позиція й напрямок беруться з `Transform` об'єкта. Спрямоване світло або прожектор (spot) без повороту світить прямо **вниз**.
- **Якщо вимкнути всі лампи, сцена не стане темною.** Коли активного світла немає, рантайм бере `Settings.Lights`, а якщо там порожньо — стандартне світло. Для темряви залиште одну лампу ввімкненою з `Intensity = 0f`. Слабке фонове світло все одно залишиться.
- Тіні одночасно відкидають щонайбільше 8 джерел світла. Для другорядних ламп ставте `WorldShadowType.None`.

## Камери

Кожна камера — це об'єкт із `CameraComponent`. Щоб дивитися через іншу:

```csharp
_camera = Get("camera_2");
RefreshCamera();
```

Для схованої або вимкненої камери `TrySwitch` повертає false, і каркас залишає попередній вигляд. Саме по собі значення `Main` вигляд не перемикає: яку камеру використати, вирішує ваша гра.

**Слідувати за об'єктом:**

```csharp
Get("main").Transform.Position = Get("crate_01").Transform.Position + new Vec3(0f, 5f, 10f);
```

**Наближення:**

```csharp
Get("main").GetComponent<CameraComponent>()!.FovDegrees = 30f;
```

Після обох змін `SyncWorld` сам оновить вигляд.

## Меші, спрайти й ефекти

```csharp
MeshComponent mesh = Get("crate_01").GetComponent<MeshComponent>()!;
mesh.Asset = "props/crate_broken"; // назва в Content, без розширення
mesh.Effect = "effects/diffuse";
mesh.Params = [new WorldEffectParam { Name = "TintColor", Value = [1f, 0.2f, 0.2f] }];

SpriteComponent sprite = Get("poster_01").GetComponent<SpriteComponent>()!;
sprite.Asset = "decals/poster_2";
sprite.Billboard = false;
Get("poster_01").Layer = 5; // вищі шари малюються зверху
```

- Асети мають бути зібрані через `Content.mgcb` гри. Якщо асет не завантажився, гра виведе в консоль `World asset '...' skipped`.
- Об'єкти з однаковим ефектом використовують один спільний екземпляр. Якщо задали параметр на кшталт `TintColor` для одного з них, задайте його для **всіх**, інакше значення перейде й на інші.

## Колізії

Додайте **Collider** (3D) або **Collider 2D** (площина землі XZ) в інспекторі. Ці два типи ніколи не взаємодіють між собою. Підпишіться один раз, до першого `SyncWorld`:

```csharp
ColliderComponent zone = Get("zone").GetComponent<ColliderComponent>()!;
zone.OnTriggerEnter += other => Console.WriteLine($"{other.Id} entered");
zone.OnTriggerExit += other => Console.WriteLine($"{other.Id} left");
```

- Якщо хоча б один із колайдерів має `IsTrigger`, спрацьовують події `OnTrigger*`. Інакше — `OnCollision*`. В обох є `Enter`, `Stay` (щокадру) та `Exit`.
- Подію отримують обидва об'єкти.
- `zone.CollidingObjects()` повертає поточні контакти. Читайте його після `SyncWorld`, а не всередині події.

### Зміна світу з події колізії

Трансформи, світло й камери можна змінювати прямо в події. Зміна з'явиться в наступному кадрі:

```csharp
Get("zone").GetComponent<ColliderComponent>()!.OnTriggerEnter += other =>
{
    if (other.Id == "player")
    {
        Get("lamp").GetComponent<LightComponent>()!.Enabled = true;
    }
};
```

### Стіни

Фізики немає: колайдери повідомляють про перетин, але нічого не зупиняють. Найпростіша стіна повертає останню вільну позицію:

```csharp
// Поле: private Vec3 _lastFree;

// Замість виклику SyncWorld() в Update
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

Поки гравець тисне на стіну, його видно зануреним у неї щонайбільше на один кадр руху. На старті гравець не повинен торкатися інших твердих колайдерів, зокрема підлоги. Для ковзання вздовж стін, гравітації чи швидких об'єктів візьміть фізичну бібліотеку.

## Додавання й видалення об'єктів

```csharp
// Додати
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

// Видалити
_world = _world with { Objects = _world.Objects.Where(o => o.Id != "bullet_1").ToArray() };
_spawns = [];
```

- Не прибирайте `_spawns = []`. Це примусово перебудовує сцену; без нього додавання одного об'єкта й видалення іншого в тому самому кадрі залишиться непоміченим.
- Робіть це в `Update` до `SyncWorld`, а не в події колізії: якщо очистити `_spawns` там, цей кадр буде порожнім. У події сховайте об'єкт через `Visible = false`, а видаліть у наступному `Update`.
- Кожна така зміна перебудовує все. Для куль та ефектів створіть запас об'єктів заздалегідь і перемикайте `Visible`.
- Щоб додати компонент, вкажіть його в `Components` під час створення об'єкта. Зміни в компоненті, доданому пізніше, не відстежуються. Якщо компонент потрібен лише часом, додайте його в редакторі й перемикайте `Enabled`.

## Перемикання й перезапуск рівнів

Об'єкти світу статичні, тому **зміни переживають повторне завантаження**. `WorldProjectLoader.Load` повертає ті самі об'єкти: уже зсунуті та з підписаними обробниками подій.

Для чистого перезапуску завжди завантажуйте через `LoadAll`, який створює нові копії:

```csharp
_world = WorldProjectLoader.LoadAll(
    [new WorldSceneSource("DemoWorld", DemoWorld.Settings, DemoWorld.Objects)]);
_spawns = [];
_lights = [];
_camera = Get("DemoWorld:main");

// Тут знову підпишіться на події колізій.
SyncWorld();
RefreshCamera();
```

- `LoadAll` додає до id назву сцени: `main` стає `DemoWorld:main`. Це стосується й `Parent`.
- Не поєднуйте його з `Load` для того самого світу. Об'єкти, уже змінені через `Load`, можуть скопіюватися у зміненому стані.

Ніщо з цього не записується у файл світу. Після закриття гри зміни зникають, тож для збережень потрібне окреме сховище.

## Типові проблеми

| Проблема | Імовірна причина |
|----------|------------------|
| На екрані нічого не змінюється | `SyncWorld` не викликається щокадру, або зміна зроблена після нього |
| `obj.Position = ...` не компілюється | Використовуйте `obj.Transform.Position` |
| Помилки типу `Vector3` | Компоненти використовують `System.Numerics.Vector3`. Перетворення в XNA: `WorldMath.ToXna` |
| Зміна в події колізії ігнорується | Гра використовує стару `SmashingEditor.World.Runtime.dll`; скопіюйте свіжу збірку |
| Сцена освітлена, хоча всі лампи вимкнено | Стандартне світло. Залиште одну лампу з `Intensity = 0f` |
| `GetComponent<T>()` повертає null | В об'єкта немає такого компонента; додайте його в редакторі |
| Подія колізії спрацьовує двічі | Ви підписалися двічі, часто після повторного `Load` |
| Рівень перезапускається у старому стані | Завантажуйте через `LoadAll` |
