using System.Threading;
using System.Threading.Tasks;
using Cysharp.Threading.Tasks;
using Outernet.MakeItSing.ClickableBuildings;
using Unity.Mathematics;
using UnityEngine;
using System.Linq;
using System.Collections.Generic;
using System;
using GLTFast;
using Placeframe.Core;
using UnityEditor;

[ExecuteAlways]
public class BuildingDebug : MonoBehaviour
{
    public string url;
    public string username;
    public string password;
    public double3 ecefPosition;
    public quaternion ecefRotation;
    public double radius;
    public Material material;

    private CancellationTokenSource _loadCancellationTokenSource;

    [SerializeField, HideInInspector]
    private string _loadedUrl;

    [SerializeField, HideInInspector]
    private string _loadedUsername;

    [SerializeField, HideInInspector]
    private string _loadedPassword;

    [SerializeField, HideInInspector]
    private double3 _loadedEcefPosition;

    [SerializeField, HideInInspector]
    private quaternion _loadedEcefRotation;

    [SerializeField, HideInInspector]
    private double _loadedRadius;

    [SerializeField, HideInInspector]
    private Mesh _buildingMesh;

    private void OnValidate()
    {
        if (
            url == _loadedUrl &&
            username == _loadedUsername &&
            password == _loadedPassword &&
            Equals(ecefPosition, _loadedEcefPosition) &&
            Equals(ecefRotation, _loadedEcefRotation) &&
            radius == _loadedRadius
        )
        {
            return;
        }

        _loadedUrl = url;
        _loadedUsername = username;
        _loadedPassword = password;
        _loadedEcefPosition = ecefPosition;
        _loadedEcefRotation = ecefRotation;
        _loadedRadius = radius;

        _loadCancellationTokenSource?.Cancel();
        _loadCancellationTokenSource?.Dispose();
        _loadCancellationTokenSource = new CancellationTokenSource();

        if (_buildingMesh != null)
        {
            DestroyImmediate(_buildingMesh);
            _buildingMesh = null;
        }

        LoadBuildings(url, username, password, ecefPosition, ecefRotation, _loadCancellationTokenSource.Token)
            .ContinueWith(x => _buildingMesh = x).Forget();
    }

    private void Update()
    {
        if (_buildingMesh != null)
            Graphics.DrawMesh(_buildingMesh, transform.localToWorldMatrix, material, gameObject.layer);
    }

    private async UniTask<Mesh> LoadBuildings(string url, string username, string password, double3 ecefPosition, quaternion ecefRotation, CancellationToken cancellationToken = default)
    {
        var api = new BuildingsAPI(url, username, password);
        var latLonHeight = Wgs84ElipsoidUtility.EcefToLatLonHeight(ecefPosition.x, ecefPosition.y, ecefPosition.z);

        var candidates = await api.GetCandidates(latLonHeight.Latitude, latLonHeight.Longitude, latLonHeight.Height, radius);
        cancellationToken.ThrowIfCancellationRequested();

        var candidateIds = candidates.buildings.Select(x => x.id).ToArray();
        var buildings = new List<GetGeometryMetadataResponse>();

        await UniTask.WhenAll(
            Batch(candidateIds, 50).Select(x => api.GetGeometryMetadata(x).ContinueWith(x =>
            {
                foreach (var resp in x.Where(x => x.outcome == "available"))
                    buildings.Add(resp);
            }))
        );

        cancellationToken.ThrowIfCancellationRequested();

        var changedBasis = LocationUtilities.ChangeBasisUnityFromEcef(ecefPosition, ecefRotation.ToDouble3x3());
        var ecefToUnityWorld = math.inverse(Double4x4.FromTranslationRotation(changedBasis.Item1, changedBasis.Item2));
        var meshesPerBuilding = await buildings.Select(building => LoadMeshesAndGenerateCombineInstances(api, ecefToUnityWorld, building, cancellationToken));
        var mesh = new Mesh();

        mesh.CombineMeshes(meshesPerBuilding.SelectMany(x => x).ToArray(), mergeSubMeshes: true);

        return mesh;
    }

    private async UniTask<CombineInstance[]> LoadMeshesAndGenerateCombineInstances(BuildingsAPI api, double4x4 ecefToUnityWorld, GetGeometryMetadataResponse building, CancellationToken cancellationToken = default)
    {
        var glb = await LoadBuildingGLB(api, building.id, cancellationToken: cancellationToken);
        var meshes = await LoadBuildingMesh(glb, cancellationToken);

        var buildingPos = new double3(
            building.metadata.asset_anchor.ecef.position_m[0],
            building.metadata.asset_anchor.ecef.position_m[1],
            building.metadata.asset_anchor.ecef.position_m[2]
        );

        var buildingRot = new quaternion(
            building.metadata.asset_anchor.ecef.quaternion_xyzw[0],
            building.metadata.asset_anchor.ecef.quaternion_xyzw[1],
            building.metadata.asset_anchor.ecef.quaternion_xyzw[2],
            building.metadata.asset_anchor.ecef.quaternion_xyzw[3]
        );

        var transform = LocationUtilities.UnityFromEcef(ecefToUnityWorld, buildingPos, buildingRot);

        var transformMatrix = Matrix4x4.TRS(
            new Vector3((float)transform.position.x, (float)transform.position.y, (float)transform.position.z),
            Quaternion.Euler(0f, 180f, 0f) * transform.rotation,
            Vector3.one
        );

        return meshes.Select(x => new CombineInstance() { mesh = x, transform = transformMatrix }).ToArray();
    }

    private IEnumerable<T[]> Batch<T>(T[] source, int maxBatchSize)
    {
        var batches = Mathf.CeilToInt(source.Length / (float)maxBatchSize);

        for (int i = 0; i < batches; i++)
            yield return source.Where((x, y) => y >= i * maxBatchSize && y < (i + 1) * maxBatchSize).ToArray();
    }

    private async UniTask<byte[]> LoadBuildingGLB(BuildingsAPI api, string buildingId, string lod = "source", int maxRetries = 6, CancellationToken cancellationToken = default)
    {
        int retries = 0;

        while (retries < maxRetries)
        {
            try
            {
                var result = await api.GetBuildingGeometry(buildingId, lod).ContinueWith(x => x.downloadHandler.data);
                return result;
            }
            catch (UnityWebRequestException requestException)
            {
                if (requestException.ResponseCode != 429)
                    throw;
            }
            catch
            {
                throw;
            }

            await UniTask.WaitForSeconds(0.05f * Mathf.Pow(2f, retries), cancellationToken: cancellationToken);
        }

        throw new Exception("Reached max retry count.");
    }

    private class NoOpDeferAgent : IDeferAgent
    {
        public Task BreakPoint()
            => Task.CompletedTask;

        public Task BreakPoint(float duration)
            => Task.CompletedTask;

        public bool ShouldDefer()
            => false;

        public bool ShouldDefer(float duration)
            => false;
    }

    private static async UniTask<Mesh[]> LoadBuildingMesh(byte[] glb, CancellationToken cancellationToken = default)
    {
        if (glb == null || glb.Length == 0)
            return null;

        var gltfImport = new GltfImport(deferAgent: new NoOpDeferAgent());
        var loaded = await gltfImport.Load(glb);

        if (!loaded)
            throw new Exception("GLB failed to load!");

        var root = new GameObject("_temp_");
        cancellationToken.Register(() => DestroyImmediate(root));

        var instantiated = await gltfImport.InstantiateMainSceneAsync(root.transform, cancellationToken);

        if (!instantiated)
            throw new Exception("GLB failed to instantiate!");

        var meshes = root.GetComponentsInChildren<MeshFilter>().Select(x => x.sharedMesh).ToArray();
        DestroyImmediate(root);
        return meshes;
    }
}
