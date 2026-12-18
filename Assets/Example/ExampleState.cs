using FofX.Stateful;
using UnityEngine;
using Outernet.LBEToolkit.StateSynchronization;

namespace Outernet.ExampleLBE
{
    public enum LoginStatus
    {
        NotLoggedIn,
        LoggingIn,
        LoggedIn,
        Error
    }

    public class ExampleState : StateObject
    {
        public StateValue<string> username { get; private set; }
        public StateValue<string> password { get; private set; }

        public StateValue<bool> loginRequested { get; private set; }
        public StateValue<LoginStatus> loginStatus { get; private set; }
        public StateValue<string> loginError { get; private set; }

        public StateValue<string> nickname { get; private set; }
        public StateValue<Color> playerColor { get; private set; }
        public StateValue<string> roomName { get; private set; }

        public StateValue<bool> roomConnectionRequested { get; private set; }
        public StateValue<bool> connectedToRoom { get; private set; }
        public StateValue<string> connectionError { get; private set; }

        public StateValue<int> playerId { get; private set; }
        public StateValue<int> hostId { get; private set; }
        public StateValue<bool> menuOpen { get; private set; }
        public StateValue<double> roomTime { get; private set; }

        public RoomState room { get; private set; }
    }

    public class RoomState : StateObject
    {
        public StateDictionary<int, PlayerData> players { get; private set; }
        public StateDictionary<int, BoxState> boxes { get; private set; }
    }

    public class PlayerData : StateObject, IKeyedStateNode<int>
    {
        public int playerId { get; private set; }
        public StateValue<string> name { get; private set; }
        public StateValue<Color> color { get; private set; }
        public StateValue<Vector3> position { get; private set; }
        public StateValue<Quaternion> rotation { get; private set; }

        void IKeyedStateNode<int>.AssignKey(int key)
            => playerId = key;
    }

    public class BoxState : StateObject, IKeyedStateNode<int>
    {
        public int boxId { get; private set; }
        public StateValue<int> ownerId { get; private set; }
        public StateValue<Vector3> localPosition { get; private set; }
        public StateValue<Quaternion> localRotation { get; private set; }
        public StateValue<Vector3> localScale { get; private set; }
        public StateValue<Color> color { get; private set; }
        public StateValue<bool> childOfReferenceFrame { get; private set; }

        void IKeyedStateNode<int>.AssignKey(int key)
            => boxId = key;
    }
}