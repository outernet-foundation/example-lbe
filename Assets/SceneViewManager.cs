using UnityEngine;

using ObserveThing;
using System;
using Nessle;
using System.Collections.Generic;

namespace Outernet.LBEToolkit.Example
{
    public class SceneViewManager : MonoBehaviour
    {
        public AvatarView avatarViewPrefab;
        public BoxView boxViewPrefab;
        public SceneContentList content;

        private Dictionary<int, AvatarView> _avatars = new Dictionary<int, AvatarView>();
        private Dictionary<int, BoxView> _boxes = new Dictionary<int, BoxView>();
        private PlayerData _localPlayer;
        private IDisposable _subscriptions;

        private SceneContentList _contentInstance;

        private void Start()
        {
            content.gameObject.SetActive(false);

            _subscriptions = new ComposedDisposable(

                ExampleLBE.State.synchronizedState.players.Subscribe(
                    onAdd: kvp =>
                    {
                        var instance = Instantiate(avatarViewPrefab, ExampleLBE.ReferenceFrame);
                        instance.Setup(kvp.Key);
                        _avatars.Add(kvp.Key, instance);
                    },
                    onRemove: kvp =>
                    {
                        var instance = _avatars[kvp.Key];
                        _avatars.Remove(kvp.Key);
                        Destroy(instance.gameObject);
                    }
                ),

                ExampleLBE.State.synchronizedState.boxes.Subscribe(
                    onAdd: kvp =>
                    {
                        if (kvp.Key < 0)
                            return;

                        var instance = Instantiate(boxViewPrefab, ExampleLBE.ReferenceFrame);
                        instance.Setup(kvp.Key);
                        _boxes.Add(kvp.Key, instance);
                    },
                    onRemove: kvp =>
                    {
                        var instance = _boxes[kvp.Key];
                        _boxes.Remove(kvp.Key);
                        Destroy(instance.gameObject);
                    }
                ),

                ExampleLBE.State.synchronizedState.players.ObservableTrack(ExampleLBE.State.playerId)
                    .Subscribe(x => _localPlayer = x.keyPresent ? x.value : default),

                ExampleLBE.State.connectedToRoom.Subscribe(connected =>
                {
                    if (connected)
                    {
                        _contentInstance = Instantiate(content, transform);
                        _contentInstance.gameObject.SetActive(true);

                        for (int i = 0; i < _contentInstance.boxes.Length; i++)
                        {
                            var id = -(i + 1);
                            var view = _contentInstance.boxes[i];

                            if (!ExampleLBE.State.synchronizedState.boxes.ContainsKey(id))
                            {
                                Destroy(view.gameObject);
                                continue;
                            }

                            _boxes.Add(id, view);
                            view.Setup(id);
                        }
                    }
                    else if (_contentInstance != null)
                    {
                        Destroy(_contentInstance.gameObject);
                    }
                })

            );
        }

        private void Update()
        {
            if (_localPlayer != null)
            {
                _localPlayer.position.value = ExampleLBE.ReferenceFrame.InverseTransformPoint(Camera.main.transform.position);
                _localPlayer.rotation.value = Quaternion.Inverse(ExampleLBE.ReferenceFrame.rotation) * Camera.main.transform.rotation;
            }
        }

        private void OnDestroy()
        {
            _subscriptions.Dispose();

            foreach (var avatar in _avatars.Values)
                Destroy(avatar);
        }

        public void WriteInitialState()
        {
            for (int i = 0; i < content.boxes.Length; i++)
                content.boxes[i].WriteInitialState(-(i + 1));
        }
    }
}