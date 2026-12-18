using System;
using System.Net.Http;
using System.Linq;
using System.Threading;

using UnityEngine;

using Unity.Mathematics;

using Cysharp.Threading.Tasks;

using FofX.Stateful;

using ObserveThing;

using Outernet.LBEToolkit.Localization;
using Outernet.LBEToolkit.StateSynchronization;

using Placeframe.Auth;
using Placeframe.Core;
using PlaceframeApiClient.Api;
using PlaceframeApiClient.Client;

namespace Outernet.LBEToolkit
{
    public abstract class LBESceneManager<TState, TSyncedState> : MonoBehaviour
        where TState : class, IStateNode, new()
        where TSyncedState : class, IStateNode, new()
    {
        public abstract string apiUrl { get; }
        public TState state { get; private set; }
        public bool inRoom => _realtimeClient?.connected ?? false;
        public double roomTime => _stateSyncManager?.roomTime ?? 0;
        public int playerId => _realtimeClient?.playerId ?? 0;
        public int hostId => _realtimeClient?.hostId ?? 0;
        public bool runInOfflineMode;

        public CameraProviderComponent cameraProvider;
        public LocalizationMapProviderComponent localizationMapProvider;
        public float localizationInterval;

        public double3 originEcefPosition;
        public quaternion originEcefRotation;

        private IRealtimeClient _realtimeClient;
        private PeerToPeerStateSyncManager<TSyncedState> _stateSyncManager;
        private PassthroughHttpHandler _httpHandler;

        public class PassthroughHttpHandler : DelegatingHandler
        {
            public PassthroughHttpHandler() { }
        }

        protected virtual void Awake()
        {
            AddSerializers(); // Add serializers for value types that aren't supported out of the box

            state = new TState();
            state.Initialize(ObservationDefaults.DefaultObservationContext, new DefaultLogger());

#if UNITY_EDITOR
            _realtimeClient = runInOfflineMode ? new OfflineRealtimeClient() : new SelfHostedLiveKitClient(apiUrl);
#else
            _realtimeClient = new SelfHostedLiveKitClient(apiUrl);
#endif

            _realtimeClient.onHostChanged += OnHostChanged;
            _realtimeClient.onPlayerEnteredRoom += OnPlayerEnteredRoom;
            _realtimeClient.onPlayerLeftRoom += OnPlayerLeftRoom;
            _realtimeClient.onDisconnectedUnexpectedly += OnLeftRoomUnexpectedly;

            _stateSyncManager = new PeerToPeerStateSyncManager<TSyncedState>(GetSyncedState(state), _realtimeClient, "example", _ => WriteInitialState());

            VisualPositioningSystem.OnEcefToUnityWorldTransformUpdated += HandleEcefToUnityWorldTransformChanged;

            _httpHandler = new PassthroughHttpHandler();

            VisualPositioningSystem.Initialize(
                apiUrl,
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

#if UNITY_EDITOR
            // apply the origin to the VPS directly for debugging purposes
            var changedBasis = LocationUtilities.ChangeBasisUnityFromEcef(originEcefPosition, originEcefRotation.ToDouble3x3());
            var mat = math.inverse(Double4x4.FromTranslationRotation(changedBasis.Item1, changedBasis.Item2));
            VisualPositioningSystem.SetEcefToUnityTransform(mat);
#endif
        }

        protected virtual void Update()
        {
            if (_stateSyncManager?.synchronized ?? false)
            {
                _stateSyncManager.SendIncrementalSync();
                _stateSyncManager.SendHighFrequencySync();
            }
        }

        protected virtual void OnDestroy()
        {
            _stateSyncManager?.Dispose();
            _stateSyncManager = null;

            _realtimeClient?.Dispose();
            _realtimeClient = null;
        }

        private void AddSerializers()
        {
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
        }

        private void HandleEcefToUnityWorldTransformChanged()
        {
            var pose = VisualPositioningSystem.EcefToUnityWorld(originEcefPosition, originEcefRotation);
            transform.position = pose.position;
            transform.rotation = pose.rotation;
        }

        private bool IsChildOf(IStateNode parent, IStateNode child)
        {
            var currUpstream = child;

            while (currUpstream != null)
            {
                if (currUpstream == parent)
                    return true;

                currUpstream = currUpstream.parent;
            }

            return false;
        }

        protected abstract TSyncedState GetSyncedState(TState state);
        protected virtual void WriteInitialState() { }
        protected virtual void OnPlayerEnteredRoom(int playerId) { }
        protected virtual void OnPlayerLeftRoom(int playerId) { }
        protected virtual void OnHostChanged(int hostId) { }
        protected virtual void OnLeftRoomUnexpectedly(string reason) { }

        protected async UniTask LogIn(string username, string password)
        {
#if UNITY_EDITOR
            if (runInOfflineMode)
                return;
#endif
            var api = new DefaultApi(
                new HttpClient(new HttpClientHandler())
                {
                    BaseAddress = new Uri(apiUrl),
                    Timeout = TimeSpan.FromSeconds(15),
                },
                new Configuration { BasePath = apiUrl, Timeout = TimeSpan.FromSeconds(15) }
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

        protected void LogOut()
        {
            _httpHandler.InnerHandler?.Dispose();

            if (VisualPositioningSystem.Localizing)
                VisualPositioningSystem.StopLocalizing();
        }

        protected async UniTask JoinRoom(string room, CancellationToken cancellationToken = default)
        {
            await _realtimeClient.Connect(room, cancellationToken);
            await _stateSyncManager.AwaitInitialSync().AttachExternalCancellation(cancellationToken);
        }

        protected async UniTask LeaveRoom(CancellationToken cancellationToken = default)
        {
            await _realtimeClient.Disconnect();
            cancellationToken.ThrowIfCancellationRequested();
        }

        public void AddHighFrequencyPrimitive(IStateValue primitive, byte syncRate)
        {
            if (!IsChildOf(_stateSyncManager.synchronizationTarget, primitive))
                throw new Exception($"Only children of {_stateSyncManager.synchronizationTarget.nodePath} can be added as high frequency primitives");

            _stateSyncManager.AddHighFrequencyPrimitive(primitive.nodePath.Substring(_stateSyncManager.synchronizationTarget.nodePath.Length), syncRate);
        }

        public void RemoveHighFrequencyPrimitive(IStateValue primitive)
        {
            if (!IsChildOf(_stateSyncManager.synchronizationTarget, primitive))
                throw new Exception($"Only children of {_stateSyncManager.synchronizationTarget.nodePath} can be added as high frequency primitives");

            _stateSyncManager.RemoveHighFrequencyPrimitive(primitive.nodePath.Substring(_stateSyncManager.synchronizationTarget.nodePath.Length));
        }
    }
}