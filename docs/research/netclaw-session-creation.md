# Creación concurrente de sesiones en Netclaw

## Alcance e identificación

El proyecto relevante es [`netclaw-dev/netclaw`](https://github.com/netclaw-dev/netclaw), no `automateyournetwork/netclaw`. El repositorio se identifica como un agente autónomo, autoalojado y basado en Akka.NET. Su README enlaza el sitio oficial `netclaw.dev`. [[README, líneas 1-44](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/README.md#L1-L44)]

Este informe fija la revisión [`5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd`](https://github.com/netclaw-dev/netclaw/tree/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd), commit `Bump OpenTelemetry from 1.16.0 to 1.17.0 (#1699)`.

## Resultado

Netclaw usa tres controles complementarios:

1. **Un `SemaphoreSlim(1, 1)` global en `SessionRegistry`.** Este gate serializa `CreateSessionAsync`, `EnsureSessionAsync`, `AttachSessionAsync`, desconexión y cierre. Protege la operación compuesta sobre `_knownSessions` y las asociaciones de conexión. [[SessionRegistry, líneas 41-80](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionRegistry.cs#L41-L80)]
2. **Un ID nuevo por creación.** `CreateSessionCoreAsync` genera `signalr/{Guid.NewGuid():N}`. Después registra el ID, enlaza la conexión y envía `StartSignalRSession`. [[SessionRegistry, líneas 84-106](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionRegistry.cs#L84-L106)]
3. **Un actor hijo por `SessionId`.** `GenericChildPerEntityParent` busca el hijo por nombre escapado. Solo crea el actor cuando `Context.Child` no lo encuentra. [[GenericChildPerEntityParent, líneas 20-57](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Actors/Hosting/GenericChildPerEntityParent.cs#L20-L57)]

No usa `ConcurrentDictionary` para este flujo. `SessionRegistry` usa `Dictionary` bajo el semáforo. `SessionConnectionMap` usa dos `Dictionary` bajo un `lock`. [[SessionConnectionMap, líneas 12-44](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionConnectionMap.cs#L12-L44)]

No implementa **single-flight**. Las solicitudes concurrentes no comparten una tarea ni un resultado. Tampoco existe una clave de idempotencia por solicitud.

## Ruta completa de chat a runtime

Netclaw no usa `POST /chat`. Usa métodos SignalR en `/hub/session`. La documentación oficial define `CreateSession` y `SendMessage` como el contrato de chat. [[SPEC-011, líneas 112-145](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/docs/spec/SPEC-011-daemon-architecture.md#L112-L145)]

1. `Program.cs` registra `SessionRegistry` como singleton y publica `SessionHub` en `/hub/session`. [[Program.cs, líneas 181-187](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Program.cs#L181-L187)] [[Program.cs, líneas 242-247](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Program.cs#L242-L247)]
2. `SessionHub.CreateSession` o `EnsureSession` delega en el singleton `SessionRegistry` con `Context.ConnectionId`. [[SessionHub, líneas 54-66](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionHub.cs#L54-L66)]
3. `SessionRegistry` toma `_sessionMutationGate`, genera o resuelve el `SessionId`, actualiza sus mapas y hace `Tell(StartSignalRSession)`. [[SessionRegistry, líneas 68-106](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionRegistry.cs#L68-L106)] [[SessionRegistry, líneas 111-160](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionRegistry.cs#L111-L160)]
4. `WithSignalRGateway` instala un `GenericChildPerEntityParent` para crear un `SignalRSessionActor` por ID. [[SignalRGatewayHostingExtensions, líneas 15-38](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/SignalRGatewayHostingExtensions.cs#L15-L38)]
5. `SignalRSessionActor` inicializa una sola canalización. Mientras inicializa, guarda los demás mensajes en su stash. [[SignalRSessionActor, líneas 71-111](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SignalRSessionActor.cs#L71-L111)] [[SignalRSessionActor, líneas 249-262](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SignalRSessionActor.cs#L249-L262)]
6. `SessionPipeline.CreateAsync` envía `JoinSession` y después los comandos al `session-manager`, siempre con el mismo `SessionId`. [[ChannelPipeline, líneas 212-270](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Actors/Channels/ChannelPipeline.cs#L212-L270)]
7. `WithSessionManager` instala otro `GenericChildPerEntityParent`. Este crea un `LlmSessionActor` por `SessionId`. Ese actor es el runtime persistente de la sesión. [[NetclawAkkaHostingExtensions, líneas 31-48](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Actors/Hosting/NetclawAkkaHostingExtensions.cs#L31-L48)]

## Semántica bajo concurrencia

### Hechos verificados

- Dos creaciones concurrentes quedan serializadas por `_sessionMutationGate`.
- Cada creación obtiene un GUID distinto.
- Si ambas usan la misma conexión, la segunda asociación desplaza la primera. El registro elimina la sesión anterior y envía `ShutdownSignalRSession`. [[SessionRegistry, líneas 88-102](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionRegistry.cs#L88-L102)]
- `SessionConnectionMap.BindNewSession` conserva una sola sesión por conexión y devuelve la sesión desplazada. [[SessionConnectionMap, líneas 20-44](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon/Gateway/SessionConnectionMap.cs#L20-L44)]
- Dos `EnsureSession` concurrentes con el mismo ID desconocido no crean dos actores. El gate hace atómica la comprobación y el registro. El padre actor reutiliza el hijo con ese ID.
- La deduplicación del runtime no proviene de una estrategia de supervisión. Proviene del enrutamiento por `SessionId`, del mailbox del padre y de `Context.Child(...).GetOrElse(ActorOf(...))`.

### Inferencias explícitas

- **Última creación ganadora para una conexión.** El código garantiza una asociación final, pero ambos llamadores pueden recibir IDs distintos. El primer ID puede quedar cerrado inmediatamente. Por tanto, el API no ofrece idempotencia ante reintentos concurrentes.
- **El actor padre funciona como barrera final de creación.** Aunque otro productor omita `SessionRegistry`, los mensajes con el mismo ID convergen en el mismo hijo mientras este exista.
- **El lock del mapa es defensa adicional.** En el flujo normal, el semáforo ya serializa sus mutaciones. El lock mantiene segura la clase si aparece otro llamador.

## Pruebas y límite de verificación

Las pruebas oficiales verifican el formato del ID, la reutilización de un ID conocido y el reemplazo de una sesión para la misma conexión. [[SessionRegistryTests, líneas 39-90](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon.Tests/Gateway/SessionRegistryTests.cs#L39-L90)] [[SessionConnectionMapTests, líneas 30-46](https://github.com/netclaw-dev/netclaw/blob/5ea93b6684b4eed59ae4e4935fb1c37dc29f04fd/src/Netclaw.Daemon.Tests/Gateway/SessionConnectionMapTests.cs#L30-L46)]

No encontré una prueba oficial con `Task.WhenAll` que ejerza creaciones simultáneas. Intenté ejecutar las pruebas del registro y del mapa. El SDK instalado es `10.0.301`, pero `global.json` exige `10.0.302`. Por tanto, la conclusión de concurrencia procede del código fijado, no de una ejecución local.
