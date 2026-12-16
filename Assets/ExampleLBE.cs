using System;
using System.Linq;
using System.Net.Http;
using System.Threading;

using UnityEngine;
using UnityEngine.InputSystem;

using Unity.Mathematics;

using Cysharp.Threading.Tasks;

using FofX.Stateful;

using Nessle;

using ObserveThing;

using Outernet.LBEToolkit;
using Outernet.LBEToolkit.Localization;
using Outernet.LBEToolkit.StateSynchronization;

using Placeframe.Core;
using Placeframe.Auth;

using PlaceframeApiClient.Api;
using PlaceframeApiClient.Client;

using static Nessle.Props;

namespace Outernet.ExampleLBE
{
    public class PassthroughHttpHandler : DelegatingHandler
    {
        public PassthroughHttpHandler() { }
    }

    public class ExampleLBE : MonoBehaviour
    {
        private static string PLACEFRAME_URL = "https://randori.outernetfoundation.org";

        public static ExampleState State { get; private set; }
        public static Transform ReferenceFrame => _instance.transform;

        private static ExampleLBE _instance;

        public bool runInOfflineMode;

        public CameraProviderComponent cameraProvider;
        public LocalizationMapProviderComponent localizationMapProvider;
        public SceneViewManager sceneViewManager;
        public float localizationInterval;
        public UIPrimitiveSet primitiveSet;

        public double3 originEcefPosition;
        public quaternion originEcefRotation;

        public PlayerColor[] playerColors;

        [Serializable]
        public struct PlayerColor
        {
            public string name;
            public Color color;
        }

        private IRealtimeClient _realtimeClient;
        private PeerToPeerStateSyncManager<SynchronizedState> _stateSyncManager;
        private IDisposable _subscriptions;
        private IDisposable _menu;
        private PassthroughHttpHandler _httpHandler;

        private InputAction _escapeAction = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/escape");
        private InputAction _magicLeapMenuButtonAction = new InputAction(type: InputActionType.Button, binding: "<MagicLeapController>/menu");

        private void Awake()
        {
            _instance = this;
            UIBuilder.primitives = primitiveSet;

            _escapeAction.Enable();
            _magicLeapMenuButtonAction.Enable();

            AddSerializers(); // Add serializers for value types that aren't supported out of the box

            State = new ExampleState();
            State.Initialize(ObservationDefaults.DefaultObservationContext, new DefaultLogger());

            State.username.value = PlayerPrefs.GetString("username");
            State.password.value = PlayerPrefs.GetString("password");

#if UNITY_EDITOR
            _realtimeClient = runInOfflineMode ? new OfflineRealtimeClient() : new SelfHostedLiveKitClient(PLACEFRAME_URL);
#else
            _realtimeClient = new SelfHostedLiveKitClient(PLACEFRAME_URL);
#endif

            _realtimeClient.onHostChanged += x => State.hostId.value = x;
            _realtimeClient.onPlayerLeftRoom += x =>
            {
                var playerData = State.synchronizedState.players[x];
                State.synchronizedState.players.Remove(x);
                RemoveHighFrequencyPrimitive(playerData.position);
                RemoveHighFrequencyPrimitive(playerData.rotation);
            };

            _realtimeClient.onDisconnectedUnexpectedly += reason =>
            {
                if (State.shouldBeConnectedToRoom.value)
                {
                    ExecuteTransaction(() =>
                    {
                        State.playerId.Reset();
                        State.hostId.Reset();
                        State.synchronizedState.Reset();
                        State.connectedToRoom.Reset();
                        State.connectionError.value = $"Disconnected unexpectedly. Reason: {reason}";
                    });
                }
            };

            _stateSyncManager = new PeerToPeerStateSyncManager<SynchronizedState>(State.synchronizedState, _realtimeClient, "example", _ => sceneViewManager.WriteInitialState());

            _subscriptions = new ComposedDisposable(

                State.shouldBeConnectedToRoom.Subscribe(shouldBeConnectedToRoom =>
                {
                    if (shouldBeConnectedToRoom)
                    {
                        Connect(State.roomName.value).Forget();
                    }
                    else
                    {
                        Disconnect().Forget();
                    }
                }),

                State.loginStatus.Subscribe(status =>
                {
                    if (status == LoginStatus.LoggedIn)
                    {
                        PlayerPrefs.SetString("username", State.username.value);
                        PlayerPrefs.SetString("password", State.password.value);
                        PlayerPrefs.Save();
                    }
                    else
                    {
                        PlayerPrefs.SetString("username", null);
                        PlayerPrefs.SetString("password", null);
                        PlayerPrefs.Save();
                    }
                }),

                State.connectedToRoom.Subscribe(connectedToRoom =>
                {
                    if (connectedToRoom)
                        State.menuOpen.value = false;
                })

            );

            State.roomName.value = "Example";
            State.playerColor.value = Color.red;
            State.menuOpen.value = true;

            VisualPositioningSystem.OnEcefToUnityWorldTransformUpdated += HandleEcefToUnityWorldTransformChanged;

            var mainUITransform = State.menuOpen.ObservableSelect(
                open =>
                {
                    var camera = Camera.main;
                    var forward = camera.transform.forward;

                    forward.y = 0;
                    forward = forward.normalized;
                    forward.y = -0.33f;

                    var position = camera.transform.position + forward;
                    var rotation = Quaternion.LookRotation(position - camera.transform.position, Vector3.up);

                    return (position, rotation);
                }
            );

            _menu = ExampleUI.MainUI(
                props: new()
                {
                    menuOpen = State.menuOpen,
                    onMenuOpenToggled = () => State.menuOpen.value = !State.menuOpen.value,
                    username = State.username,
                    password = State.password,
                    logInStatus = State.loginStatus,
                    loginError = Operators.ObservableCombineValues(
                        State.loginStatus, State.loginError,
                        (status, error) => status == LoginStatus.Error ? error : null
                    ),
                    onLoginSelected = (username, password) =>
                    {
                        State.username.value = username;
                        State.password.value = password;
                        LogInAndInitialize(PLACEFRAME_URL, username, password).Forget();
                    },
                    onLogOutSelected = () =>
                    {
                        State.loginStatus.value = LoginStatus.NotLoggedIn;
                        VisualPositioningSystem.StopLocalizing();
                        _httpHandler.InnerHandler?.Dispose();
                    },
                    nickname = Operators.ObservableCombineValues(
                        State.username, State.nickname,
                        (username, nickname) => string.IsNullOrEmpty(nickname) ? username : nickname
                    ),
                    roomName = State.roomName,
                    playerColor = State.playerColor,
                    playerColors = List(playerColors.Select(x => new ExampleUI.TypedDropdownElementProps<Color>() { label = Value(x.name), value = x.color })),
                    roomConnectionStatus = Operators.ObservableCombineValues(
                        State.shouldBeConnectedToRoom,
                        State.connectedToRoom,
                        (shouldBeConnected, connected) =>
                        {
                            if (shouldBeConnected && connected)
                                return ConnectionStatus.Connected;

                            if (shouldBeConnected && !connected)
                                return ConnectionStatus.Connecting;

                            return ConnectionStatus.Disconnected;
                        }
                    ),
                    onJoinRoomSelected = (room, name, color) =>
                    {
                        State.roomName.value = room;
                        State.nickname.value = name;
                        State.playerColor.value = color;
                        State.shouldBeConnectedToRoom.value = true;
                    },
                    onLeaveRoomSelected = () => State.shouldBeConnectedToRoom.value = false
                }
            );

            _httpHandler = new PassthroughHttpHandler();

            VisualPositioningSystem.Initialize(
                PLACEFRAME_URL,
#if UNITY_EDITOR
                new NoOpCameraProvider(),
#else
                cameraProvider,
#endif
                Debug.Log,
                Debug.LogWarning,
                Debug.LogError,
                httpMessageHandler: _httpHandler
            );

            VisualPositioningSystem.SetLocalizationMaps(localizationMapProvider.maps.ToArray());

            localizationMapProvider.onMapAdded += VisualPositioningSystem.AddLocalizationMap;
            localizationMapProvider.onMapRemoved += VisualPositioningSystem.RemoveLocalizationMap;

            if (!string.IsNullOrEmpty(State.username.value) && !string.IsNullOrEmpty(State.password.value))
                LogInAndInitialize(PLACEFRAME_URL, State.username.value, State.password.value).Forget();
        }

        private void Update()
        {
            if (_magicLeapMenuButtonAction.WasPerformedThisFrame() || _escapeAction.WasPerformedThisFrame())
                State.menuOpen.value = !State.menuOpen.value;

            if (_stateSyncManager?.synchronized ?? false)
            {
                _stateSyncManager.SendIncrementalSync();
                _stateSyncManager.SendHighFrequencySync();
                State.roomTime.value = _stateSyncManager.roomTime;
            }
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();
            _subscriptions = null;

            _stateSyncManager?.Dispose();
            _stateSyncManager = null;

            _realtimeClient?.Dispose();
            _realtimeClient = null;

            _menu?.Dispose();
        }

        private async UniTask LogInAndInitialize(string backendUrl, string username, string password)
        {
            State.loginStatus.value = LoginStatus.LoggingIn;

#if UNITY_EDITOR
            if (runInOfflineMode)
            {
                State.loginStatus.value = LoginStatus.LoggedIn;
                return;
            }
#endif
            try
            {
                var api = new DefaultApi(
                    new HttpClient(new HttpClientHandler())
                    {
                        BaseAddress = new Uri(backendUrl),
                        Timeout = TimeSpan.FromSeconds(15),
                    },
                    new Configuration { BasePath = backendUrl, Timeout = TimeSpan.FromSeconds(15) }
                );

                var serverInfo = await api.GetServerInfoAsync();
                var httpHandler = default(HttpMessageHandler);

                if (serverInfo.AuthMode == PlaceframeApiClient.Model.ServerInfo.AuthModeEnum.Disabled)
                {
                    httpHandler = new AnonymousIdentityHttpHandler(SystemInfo.deviceUniqueIdentifier) { InnerHandler = new HttpClientHandler() };
                }
                else
                {
                    var handler = new TokenServerHttpHandler(
                        Debug.Log,
                        Debug.LogWarning,
                        Debug.LogError
                    )
                    { InnerHandler = new HttpClientHandler() };

                    await handler.Login(
                        serverInfo.TokenUrl,
                        serverInfo.Audience,
                        username,
                        password
                    );

                    httpHandler = handler;
                }

                _httpHandler.InnerHandler = httpHandler;

                VisualPositioningSystem.StartLocalizing(localizationInterval);

#if UNITY_EDITOR
                // apply the origin to the VPS directly for debugging purposes
                var changedBasis = LocationUtilities.ChangeBasisUnityFromEcef(originEcefPosition, originEcefRotation.ToDouble3x3());
                var mat = math.inverse(Double4x4.FromTranslationRotation(changedBasis.Item1, changedBasis.Item2));
                VisualPositioningSystem.SetEcefToUnityTransform(mat);
#endif
            }
            catch (Exception exc)
            {
                State.loginError.value = exc.Message;
                State.loginStatus.value = LoginStatus.Error;
                throw;
            }

            State.loginStatus.value = LoginStatus.LoggedIn;
        }

        private void HandleEcefToUnityWorldTransformChanged()
        {
            var pose = VisualPositioningSystem.EcefToUnityWorld(originEcefPosition, originEcefRotation);
            transform.position = pose.position;
            transform.rotation = pose.rotation;
        }

        private void AddSerializers()
        {
            JSONSerialization.AddSerializer(
                JSONSerializers.ToDouble2,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToDouble3,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToVector2,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToVector3,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToVector4,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToQuaternion,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                JSONSerializers.ToColor,
                JSONSerializers.ToJSON
            );

            JSONSerialization.AddSerializer(
                json => DateTime.Parse(json.Value),
                value => value.ToUniversalTime().ToString("O")
            );

            JSONSerialization.AddSerializer<quaternion>(
                x => JSONSerializers.ToQuaternion(x),
                x => JSONSerializers.ToJSON(x)
            );
        }

        private async UniTask Connect(string room, CancellationToken cancellationToken = default)
        {
            try
            {
                await _realtimeClient.Connect(room, cancellationToken);
                await _stateSyncManager.AwaitInitialSync().AttachExternalCancellation(cancellationToken);

                ExecuteTransaction(() =>
                {
                    State.hostId.value = _realtimeClient.hostId;
                    State.playerId.value = _realtimeClient.playerId;
                    State.connectedToRoom.value = true;

                    var playerData = State.synchronizedState.players.Add(State.playerId.value);
                    playerData.name.value = State.nickname.value;
                    playerData.color.value = State.playerColor.value;
                });

                var playerData = State.synchronizedState.players[State.playerId.value];

                AddHighFrequencyPrimitive(playerData.position, 16);
                AddHighFrequencyPrimitive(playerData.rotation, 16);
            }
            catch (Exception exc)
            {
                if (exc is OperationCanceledException)
                    return;

                ExecuteTransaction(() =>
                {
                    State.connectionError.value = exc.Message;
                    State.connectedToRoom.value = false;
                });

                throw;
            }
        }

        private async UniTask Disconnect(CancellationToken cancellationToken = default)
        {
            try
            {
                var disconnectTask = _realtimeClient.Disconnect();

                ExecuteTransaction(() =>
                {
                    State.playerId.Reset();
                    State.hostId.Reset();
                    State.synchronizedState.Reset();
                    State.connectedToRoom.value = false;
                });

                await disconnectTask;
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch (Exception exc)
            {
                if (exc is OperationCanceledException)
                    return;

                ExecuteTransaction(() =>
                {
                    State.connectionError.value = exc.Message;
                    State.connectedToRoom.value = false;
                });

                throw;
            }
        }

        private void ExecuteTransaction(Action transaction)
            => State.context.ExecuteBatchOperation(transaction);


        public static void AddHighFrequencyPrimitive(IStateValue primitive, byte syncRate)
        {
            if (!primitive.nodePath.StartsWith(State.synchronizedState.nodePath))
                throw new Exception($"Only children of {State.synchronizedState.nodePath} can be added as high frequency primitives");

            _instance._stateSyncManager.AddHighFrequencyPrimitive(primitive.nodePath.Substring(State.synchronizedState.nodePath.Length), syncRate);
        }

        public static void RemoveHighFrequencyPrimitive(IStateValue primitive)
        {
            if (!primitive.nodePath.StartsWith(State.synchronizedState.nodePath))
                throw new Exception($"Only children of {State.synchronizedState.nodePath} can be added as high frequency primitives");

            _instance._stateSyncManager.RemoveHighFrequencyPrimitive(primitive.nodePath.Substring(State.synchronizedState.nodePath.Length));
        }
    }
}