using System;
using ObserveThing;
using UnityEngine;

namespace Outernet.ExampleLBE
{
    [ExecuteAlways]
    public class BoxView : MonoBehaviour
    {
        [SerializeField]
        private Color _color;

        [SerializeField]
        private Renderer _boxRenderer;

        [SerializeField]
        private ReferenceFrameXRGrabInteractable _grabbable;

        private BoxState _state;
        private bool _isMine;
        private IDisposable _subscriptions;

        private MaterialPropertyBlock _propBlock;

        private void Awake()
        {
            if (!Application.isPlaying)
                return;

            _grabbable.firstSelectEntered.AddListener(_ =>
            {
                _state.ownerId.value = ExampleLBE.State.playerId.value;
                _state.childOfReferenceFrame.value = true;
            });
            _grabbable.lastSelectExited.AddListener(_ =>
            {
                if (_state.ownerId.value == ExampleLBE.State.playerId.value)
                    _state.ownerId.value = 0;
            });
        }

        private void Update()
        {
            if (!Application.isPlaying)
                return;

            if (_isMine)
            {
                if (transform.localPosition != _state.localPosition.value ||
                    transform.localRotation != _state.localRotation.value ||
                    transform.localScale != _state.localScale.value)
                {
                    _state.context.ExecuteBatchOperation(() =>
                    {
                        _state.localPosition.value = transform.localPosition;
                        _state.localRotation.value = transform.localRotation;
                        _state.localScale.value = transform.localScale;
                    });
                }
            }
            else
            {
                transform.localPosition = Vector3.Lerp(transform.localPosition, _state.localPosition.value, Time.deltaTime * 16f);
                transform.localRotation = Quaternion.Lerp(transform.localRotation, _state.localRotation.value, Time.deltaTime * 16f);
                transform.localScale = Vector3.Lerp(transform.localScale, _state.localScale.value, Time.deltaTime * 16f);
            }
        }

        private void OnDestroy()
        {
            if (!Application.isPlaying)
                return;

            _subscriptions?.Dispose();
        }

        private void OnEnable()
        {
            SetColor(_color);
        }

        private void OnValidate()
        {
            // Called automatically when Inspector values change
            SetColor(_color);
        }

        private void OnDisable()
        {
            // Clean up overrides when the component is disabled or removed
            if (_boxRenderer != null)
                _boxRenderer.SetPropertyBlock(null);
        }

        private void SetColor(Color color)
        {
            _color = color;

            if (_boxRenderer == null)
                return;

            if (_propBlock == null)
                _propBlock = new MaterialPropertyBlock();

            // Fetch existing overrides first so you don't wipe out other scripts' changes
            _boxRenderer.GetPropertyBlock(_propBlock);

            _propBlock.SetColor("_BaseColor", color);

            _boxRenderer.SetPropertyBlock(_propBlock);
        }

        public void Setup(int boxId)
        {
            _grabbable.referenceFrame = ExampleLBE.ReferenceFrame;
            _state = ExampleLBE.State.synchronizedState.boxes[boxId];

            _subscriptions = new ComposedDisposable(
                _state.color.Subscribe(SetColor),
                _state.childOfReferenceFrame.Subscribe(childOfReferenceFrame =>
                {
                    if (childOfReferenceFrame)
                        transform.SetParent(ExampleLBE.ReferenceFrame);
                }),
                Operators.ObservableCombineValues(ExampleLBE.State.playerId, _state.ownerId).Subscribe(x =>
                {
                    if (x.Item1 == 0)
                        return;

                    if (x.Item1 == x.Item2)
                    {
                        _isMine = true;

                        ExampleLBE.AddHighFrequencyPrimitive(_state.localPosition, 16);
                        ExampleLBE.AddHighFrequencyPrimitive(_state.localRotation, 16);
                        ExampleLBE.AddHighFrequencyPrimitive(_state.localScale, 16);
                    }
                    else
                    {
                        _isMine = false;

                        ExampleLBE.RemoveHighFrequencyPrimitive(_state.localPosition);
                        ExampleLBE.RemoveHighFrequencyPrimitive(_state.localRotation);
                        ExampleLBE.RemoveHighFrequencyPrimitive(_state.localScale);

                        if (x.Item2 != 0)
                            transform.parent = ExampleLBE.ReferenceFrame; // if we're being grabbed remotely, coordinates will be relative to the reference frame
                    }
                })
            );
        }

        public void WriteInitialState(int boxId)
        {
            var boxState = ExampleLBE.State.synchronizedState.boxes.GetOrAdd(boxId);
            boxState.localPosition.value = transform.localPosition;
            boxState.localRotation.value = transform.localRotation;
            boxState.localScale.value = transform.localScale;
            boxState.color.value = _color;
        }
    }
}