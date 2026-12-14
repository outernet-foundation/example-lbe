using System;
using System.Collections.Generic;
using FofX.Stateful;
using UnityEditor;
using UnityEngine;
using ObserveThing;

namespace Outernet.LBEToolkit.Example
{
    [CustomEditor(typeof(ExampleLBE))]
    public class ExampleLBEInspector : Editor
    {
        private HashSet<string> _showStatuses = new HashSet<string>();
        private IDisposable _subscription;

        public override void OnInspectorGUI()
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = !EditorApplication.isPlaying;
            DrawDefaultInspector();
            GUI.enabled = wasEnabled;

            if (EditorApplication.isPlaying && ExampleLBE.State != null)
                NodeEditors.DrawObservableNodeInspector(ExampleLBE.State, _showStatuses);
        }

        private void OnEnable()
        {
            _subscription?.Dispose();
            _subscription = null;

            if (ExampleLBE.State != null)
                _subscription = ExampleLBE.State.ObservableCombineRecursive().Subscribe(_ => Repaint());
        }

        private void OnDisable()
        {
            _subscription?.Dispose();
            _subscription = null;
        }
    }
}