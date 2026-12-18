using System;
using System.Linq;

using UnityEngine;
using UnityEngine.InputSystem;

using Cysharp.Threading.Tasks;

using FofX.Stateful;

using Nessle;

using ObserveThing;

using Outernet.LBEToolkit;

using static Nessle.Props;

namespace Outernet.ExampleLBE
{
    public class ExampleLBE : LBESceneManager<ExampleState, RoomState>
    {
        public static ExampleState State => _instance?.state;
        public static Transform ReferenceFrame => _instance?.transform;
        private static ExampleLBE _instance;

        public SceneViewManager sceneViewManager;
        public UIPrimitiveSet primitiveSet;

        public PlayerColor[] playerColors;

        [Serializable]
        public struct PlayerColor
        {
            public string name;
            public Color color;
        }

        public override string apiUrl => "https://randori.outernetfoundation.org";

        private IDisposable _subscriptions;
        private IDisposable _menu;

        private InputAction _escapeAction = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/escape");
        private InputAction _magicLeapMenuButtonAction = new InputAction(type: InputActionType.Button, binding: "<MagicLeapController>/menu");

        protected override void Awake()
        {
            base.Awake();

            _instance = this;
            UIBuilder.primitives = primitiveSet;

            _escapeAction.Enable();
            _magicLeapMenuButtonAction.Enable();

            State.roomName.value = "Example";
            State.playerColor.value = Color.red;
            State.menuOpen.value = true;
            State.username.value = PlayerPrefs.GetString("username");
            State.password.value = PlayerPrefs.GetString("password");

            if (!string.IsNullOrEmpty(State.username.value) && !string.IsNullOrEmpty(State.password.value))
                State.loginRequested.value = true;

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
                        State.loginRequested.value = true;
                    },
                    onLogOutSelected = () => State.loginRequested.value = false,
                    nickname = Operators.ObservableCombineValues(
                        State.username, State.nickname,
                        (username, nickname) => string.IsNullOrEmpty(nickname) ? username : nickname
                    ),
                    roomName = State.roomName,
                    playerColor = State.playerColor,
                    playerColors = List(playerColors.Select(x => new ExampleUI.TypedDropdownElementProps<Color>() { label = Value(x.name), value = x.color })),
                    roomConnectionStatus = Operators.ObservableCombineValues(
                        State.roomConnectionRequested,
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
                        State.roomConnectionRequested.value = true;
                    },
                    onLeaveRoomSelected = () => State.roomConnectionRequested.value = false
                }
            );

            _subscriptions = new ComposedDisposable(

                State.loginRequested.Subscribe(loginRequested =>
                {
                    if (loginRequested)
                    {
                        LogInInternal(State.username.value, State.password.value).Forget();
                    }
                    else
                    {
                        State.loginStatus.value = LoginStatus.NotLoggedIn;
                        LogOut();
                    }
                }),

                Operators.ObservableCombineValues(
                    State.loginStatus,
                    State.roomConnectionRequested,
                    (loginStatus, roomConnectionRequested) => loginStatus == LoginStatus.LoggedIn && roomConnectionRequested
                ).Subscribe(shouldBeConnectedToRoom =>
                {
                    if (shouldBeConnectedToRoom)
                    {
                        JoinRoomInternal(State.roomName.value, State.nickname.value, State.playerColor.value).Forget();
                    }
                    else
                    {
                        LeaveRoom().Forget();
                        State.connectedToRoom.value = false;
                        State.room.Reset();
                    }
                })

            );
        }

        protected override void Update()
        {
            base.Update();

            if (_magicLeapMenuButtonAction.WasPerformedThisFrame() || _escapeAction.WasPerformedThisFrame())
                State.menuOpen.value = !State.menuOpen.value;

            if (inRoom)
                State.roomTime.value = roomTime;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();

            _subscriptions.Dispose();
            _subscriptions = null;

            _menu?.Dispose();
        }

        protected override RoomState GetSyncedState(ExampleState state)
        {
            return state.room;
        }

        protected override void WriteInitialState()
        {
            sceneViewManager.WriteInitialState();
        }

        protected override void OnPlayerLeftRoom(int playerId)
        {
            State.room.players.Remove(playerId);
        }

        protected override void OnLeftRoomUnexpectedly(string reason)
        {
            LeaveRoom().Forget();
            State.connectedToRoom.value = false;
            State.playerId.value = 0;
            State.hostId.value = 0;
            State.room.Reset();

            State.connectionError.value = $"Disconnected unexpectedly. Reason: {reason}";
        }

        private async UniTask LogInInternal(string username, string password)
        {
            try
            {
                State.loginStatus.value = LoginStatus.LoggingIn;
                await LogIn(username, password);
                PlayerPrefs.SetString("username", username);
                PlayerPrefs.SetString("password", password);
                State.loginStatus.value = LoginStatus.LoggedIn;
            }
            catch (Exception exc)
            {
                State.loginError.value = exc.Message;
                State.loginStatus.value = LoginStatus.Error;
                throw;
            }
        }

        private async UniTask JoinRoomInternal(string room, string nickname, Color color)
        {
            try
            {
                await JoinRoom(room);
            }
            catch (Exception exc)
            {
                State.connectionError.value = exc.Message;
                throw;
            }

            ExecuteTransaction(() =>
            {
                State.hostId.value = hostId;
                State.playerId.value = playerId;
                State.connectedToRoom.value = true;

                var playerData = State.room.players.Add(State.playerId.value);
                playerData.name.value = nickname;
                playerData.color.value = color;
            });

            var playerData = State.room.players[State.playerId.value];

            AddHighFrequencyPrimitive(playerData.position, 16);
            AddHighFrequencyPrimitive(playerData.rotation, 16);

            State.menuOpen.value = false;
        }

        private void ExecuteTransaction(Action transaction)
            => State.context.ExecuteBatchOperation(transaction);


        new public static void AddHighFrequencyPrimitive(IStateValue primitive, byte syncRate)
            => ((LBESceneManager<ExampleState, RoomState>)_instance).AddHighFrequencyPrimitive(primitive, syncRate);

        new public static void RemoveHighFrequencyPrimitive(IStateValue primitive)
            => ((LBESceneManager<ExampleState, RoomState>)_instance).RemoveHighFrequencyPrimitive(primitive);
    }
}