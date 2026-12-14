<img src="images/area-events.svg" alt="Events and input" width="100%">

# Events and input

A message bus that lets systems talk without references to each other, and one input wrapper that
works under every Active Input Handling setting.

Folders: `Engine/Events`, `Engine/InputCompat`.

## Key types

| Type | What it does |
|---|---|
| `Messenger`, `Messenger<T>`, `Messenger<T, U>`, `Messenger<T, U, V>` | String-keyed events with up to three typed arguments |
| `InputCompat` | A drop-in for `UnityEngine.Input`. With the legacy manager it forwards every call. With only the Input System it rebuilds the same members on the new system |
| `DraggableObject`, touch handlers | Drag and touch helpers for world objects |
| `FingerGesturesBroadcaster` | Turns FingerGestures events into messages, if you use that asset |

## Example

```csharp
using Engine.Events;

void OnEnable()  { Messenger<float>.AddListener("score-changed", OnScore); }
void OnDisable() { Messenger<float>.RemoveListener("score-changed", OnScore); }
void OnScore(float value) { /* update the HUD */ }

// anywhere else
Messenger<float>.Broadcast("score-changed", 10f);
Messenger.Broadcast("game-over");
```

```csharp
using Engine;

// The same call works with the legacy Input Manager or the Input System.
float h = InputCompat.GetAxis("Horizontal");
if (InputCompat.GetButtonDown("Fire1")) { Fire(); }
```

## Notes

- Remove listeners in `OnDisable` or `OnDestroy`, so a disabled or destroyed object stops receiving
  events.
- `InputCompat` has its own assembly (`Engine.InputCompat`), so plugin code in `Assets/Plugins` can use
  it too.
