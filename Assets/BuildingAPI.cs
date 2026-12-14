using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine.Networking;

namespace Outernet.MakeItSing.ClickableBuildings
{
    public struct GetCandidatesRequest
    {
        public double lat;
        public double lon;
        public double height;
        public double accuracy_h_m;
        public double radius;
    }

    public struct GetCandidatesResponse
    {
        public BuildingData[] buildings;
    }

    public struct BuildingData
    {
        public string id;
        public float lat;
        public float lon;
        public float height;
        public float distance_m;
        public string lod;
    }

    public struct GetHeightRequest
    {
        public float lat;
        public float lon;
    }

    public struct GetHeightResponse
    {
        public string frame;
        public float lat;
        public float lon;
        public float ellipsoid_height_m;
        public float[] ltp_enu_m;
    }

    public struct GetGeometryMetadataRequest
    {
        public string[] ids;
    }

    public struct GetGeometryMetadataResponse
    {
        public string id;
        public string outcome;
        public GeometryMetadata metadata;
    }

    public struct GeometryMetadata
    {
        public string id;
        public Dictionary<string, LodDataResponse> lods;
        public string frame;
        public string placement;
        public Dictionary<string, string> source_ids;
        public string source_lod;
        public string geometry_revision;
        public string geometry_source;
        public string lod_release_id;
        public AssetAnchorData asset_anchor;
        public FrameTransformData frame_transform;
    }

    public struct FrameTransformData
    {
        public double[] ltp_to_ecef;
    }

    public struct LodDataResponse
    {
        public int triangles;
        public int size_bytes;
        public string sha256;
    }

    public struct AssetAnchorData
    {
        public EcefAnchorData ecef;
    }

    public struct EcefAnchorData
    {
        public double[] position_m;
        public float[] quaternion_xyzw;
        public double[] local_to_ecef;
    }

    public class BuildingsAPI
    {
        public string url;
        public string username;
        public string password;
        public bool configured => !string.IsNullOrEmpty(url) && !string.IsNullOrEmpty(username) && !string.IsNullOrEmpty(password);

        public BuildingsAPI() { }

        public BuildingsAPI(string url, string username, string password)
        {
            this.url = url;
            this.username = username;
            this.password = password;
        }

        private UniTask<TResponse> GET<TResponse>(string url, Dictionary<string, string> headers = default)
            => GET(url, headers).ContinueWith(x => Newtonsoft.Json.JsonConvert.DeserializeObject<TResponse>(x.downloadHandler.text));

        private async UniTask<UnityWebRequest> GET(string url, Dictionary<string, string> headers = default)
        {
            UnityWebRequest request = new UnityWebRequest(url, "GET") { downloadHandler = new DownloadHandlerBuffer() };

            if (headers != null)
            {
                foreach (var kvp in headers)
                    request.SetRequestHeader(kvp.Key, kvp.Value);
            }

            await request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
                throw new Exception($"Upload failed: {request.error}\nResponse: {request.downloadHandler.text}");

            return request;
        }

        private UniTask<TResponse> POST<TResponse>(string url, object body, Dictionary<string, string> headers = default)
            => POST(url, body, headers).ContinueWith(x => Newtonsoft.Json.JsonConvert.DeserializeObject<TResponse>(x.downloadHandler.text));

        private UniTask<UnityWebRequest> POST(string url, object body, Dictionary<string, string> headers = default)
            => POST(url, System.Text.Encoding.UTF8.GetBytes(Newtonsoft.Json.JsonConvert.SerializeObject(body)), "application/json", headers);

        private UniTask<TResponse> POST<TResponse>(string url, byte[] body, string contentType, Dictionary<string, string> headers = default)
            => POST(url, body, contentType, headers).ContinueWith(x => Newtonsoft.Json.JsonConvert.DeserializeObject<TResponse>(x.downloadHandler.text));

        private async UniTask<UnityWebRequest> POST(string url, byte[] body, string contentType, Dictionary<string, string> headers = default)
        {
            UnityWebRequest request = new UnityWebRequest(url, "POST")
            {
                uploadHandler = new UploadHandlerRaw(body),
                downloadHandler = new DownloadHandlerBuffer()
            };

            request.SetRequestHeader("Content-Type", contentType);

            if (headers != null)
            {
                foreach (var kvp in headers)
                    request.SetRequestHeader(kvp.Key, kvp.Value);
            }

            await request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success)
                throw new Exception($"Upload failed: {request.error}\nResponse: {request.downloadHandler.text}");

            return request;
        }

        private string GetEncodedCredentials()
        {
            var plainTextBytes = System.Text.Encoding.UTF8.GetBytes($"{username}:{password}");
            return Convert.ToBase64String(plainTextBytes);
        }

        public UniTask<GetCandidatesResponse> GetCandidates(double lat, double lon, double height, double radius, double accuracy = 0)
            => POST<GetCandidatesResponse>($"{url}/candidates", new GetCandidatesRequest() { lat = lat, lon = lon, height = height, accuracy_h_m = accuracy, radius = radius }, new() { { "Authorization", $"Basic {GetEncodedCredentials()}" } });

        public UniTask<GetGeometryMetadataResponse[]> GetGeometryMetadata(string[] ids)
            => POST<GetGeometryMetadataResponse[]>($"{url}/building-geometry-metadata", new GetGeometryMetadataRequest() { ids = ids }, new() { { "Authorization", $"Basic {GetEncodedCredentials()}" } });

        public UniTask<GeometryMetadata> GetGeometryMetadata(string id)
            => GET<GeometryMetadata>($"{url}/buildings/{id}/geometry-metadata", new() { { "Authorization", $"Basic {GetEncodedCredentials()}" } });

        public UniTask<UnityWebRequest> GetBuildingGeometry(string buildingId, string lod = "source")
            => GET($"{url}/buildings/{buildingId}/geometry?lod={lod}&anchorPose=ECEF", new() { { "Authorization", $"Basic {GetEncodedCredentials()}" } });

        public UniTask<UnityWebRequest> GetBuildingGlb(string sha256)
            => GET($"{url}/artifacts/sha256/{sha256}.glb", new() { { "Authorization", $"Basic {GetEncodedCredentials()}" } });
    }
}