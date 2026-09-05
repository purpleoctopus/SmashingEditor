using System.Numerics;

namespace SmashingEditor.World;

/// <summary>
/// Overlap contacts for one collider. Valid until the next <c>WorldCollision.Step</c>.
/// Subscribe to enter/exit from game code; world files cannot store delegates.
/// </summary>
internal sealed class CollisionContacts
{
    private readonly List<WorldObject> _current = [];
    private readonly List<WorldObject> _pending = [];

    public IReadOnlyList<WorldObject> Current => _current;

    public void Begin() => _pending.Clear();

    public void Add(WorldObject other) => _pending.Add(other);

    public void Commit(
        Action<WorldObject>? enter,
        Action<WorldObject>? stay,
        Action<WorldObject>? exit,
        Action<WorldObject>? triggerEnter,
        Action<WorldObject>? triggerStay,
        Action<WorldObject>? triggerExit,
        Func<WorldObject, bool> isTrigger)
    {
        for (int i = 0; i < _current.Count; i++)
        {
            WorldObject other = _current[i];
            if (Contains(_pending, other))
            {
                continue;
            }

            if (isTrigger(other))
            {
                triggerExit?.Invoke(other);
            }
            else
            {
                exit?.Invoke(other);
            }
        }

        for (int i = 0; i < _pending.Count; i++)
        {
            WorldObject other = _pending[i];
            bool trigger = isTrigger(other);
            if (!Contains(_current, other))
            {
                if (trigger)
                {
                    triggerEnter?.Invoke(other);
                }
                else
                {
                    enter?.Invoke(other);
                }
            }
            else if (trigger)
            {
                triggerStay?.Invoke(other);
            }
            else
            {
                stay?.Invoke(other);
            }
        }

        _current.Clear();
        for (int i = 0; i < _pending.Count; i++)
        {
            _current.Add(_pending[i]);
        }
    }

    private static bool Contains(List<WorldObject> list, WorldObject obj)
    {
        for (int i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], obj))
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class ColliderComponent : Component
{
    public const float DefaultRadius = 0.5f;

    private readonly CollisionContacts _contacts = new();
    private WorldColliderKind _kind;
    private Vector3 _center;
    private Vector3 _size = Vector3.One;
    private float _radius = DefaultRadius;
    private bool _isTrigger;

    public WorldColliderKind Kind
    {
        get => _kind;
        set => Set(ref _kind, value, WorldDirty.None);
    }

    public Vector3 Center
    {
        get => _center;
        set => Set(ref _center, value, WorldDirty.None);
    }

    public Vector3 Size
    {
        get => _size;
        set => Set(ref _size, value, WorldDirty.None);
    }

    public float Radius
    {
        get => _radius;
        set => Set(ref _radius, value, WorldDirty.None);
    }

    public bool IsTrigger
    {
        get => _isTrigger;
        set => Set(ref _isTrigger, value, WorldDirty.None);
    }

    public IReadOnlyList<WorldObject> CollidingObjects() => _contacts.Current;

    public event Action<WorldObject>? OnCollisionEnter;
    public event Action<WorldObject>? OnCollisionStay;
    public event Action<WorldObject>? OnCollisionExit;
    public event Action<WorldObject>? OnTriggerEnter;
    public event Action<WorldObject>? OnTriggerStay;
    public event Action<WorldObject>? OnTriggerExit;

    internal void BeginContacts() => _contacts.Begin();

    internal void AddContact(WorldObject other) => _contacts.Add(other);

    internal void EndContacts()
    {
        _contacts.Commit(
            OnCollisionEnter,
            OnCollisionStay,
            OnCollisionExit,
            OnTriggerEnter,
            OnTriggerStay,
            OnTriggerExit,
            other => IsTrigger || other.GetComponent<ColliderComponent>() is { IsTrigger: true });
    }
}

public sealed class Collider2DComponent : Component
{
    public const float DefaultRadius = 0.5f;

    private readonly CollisionContacts _contacts = new();
    private WorldCollider2DKind _kind;
    private Vector3 _center;
    private Vector3 _size = Vector3.One;
    private float _radius = DefaultRadius;
    private bool _isTrigger;

    /// <summary>Box or circle in the XZ ground plane. Y on center/size is ignored.</summary>
    public WorldCollider2DKind Kind
    {
        get => _kind;
        set => Set(ref _kind, value, WorldDirty.None);
    }

    public Vector3 Center
    {
        get => _center;
        set => Set(ref _center, value, WorldDirty.None);
    }

    public Vector3 Size
    {
        get => _size;
        set => Set(ref _size, value, WorldDirty.None);
    }

    public float Radius
    {
        get => _radius;
        set => Set(ref _radius, value, WorldDirty.None);
    }

    public bool IsTrigger
    {
        get => _isTrigger;
        set => Set(ref _isTrigger, value, WorldDirty.None);
    }

    public IReadOnlyList<WorldObject> CollidingObjects() => _contacts.Current;

    public event Action<WorldObject>? OnCollisionEnter;
    public event Action<WorldObject>? OnCollisionStay;
    public event Action<WorldObject>? OnCollisionExit;
    public event Action<WorldObject>? OnTriggerEnter;
    public event Action<WorldObject>? OnTriggerStay;
    public event Action<WorldObject>? OnTriggerExit;

    internal void BeginContacts() => _contacts.Begin();

    internal void AddContact(WorldObject other) => _contacts.Add(other);

    internal void EndContacts()
    {
        _contacts.Commit(
            OnCollisionEnter,
            OnCollisionStay,
            OnCollisionExit,
            OnTriggerEnter,
            OnTriggerStay,
            OnTriggerExit,
            other => IsTrigger || other.GetComponent<Collider2DComponent>() is { IsTrigger: true });
    }
}
