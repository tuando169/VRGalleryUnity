using System;
using System.IO;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Networking;
using GLTFast;
using System.Threading.Tasks;

public class RoomSpawner : MonoBehaviour
{
    [Header("Tên file JSON (không cần đuôi) trong Resources/")]
    public string jsonFileName = "room2";

    [Header("Camera chính")]
    public Camera mainCamera;

    [Header("Chiều cao sàn (Y)")]
    public float floorY = 0f;

    [Header("Kích thước sàn (X,Z)")]
    public Vector2 floorSize = new Vector2(50, 50);

    [Header("Màu sàn")]
    public Color floorColor = new Color(0.85f, 0.85f, 0.85f);

    [Header("Tỉ lệ chiều cao tường (1 = giữ nguyên, 0.5 = thấp một nửa)")]
    public float wallHeightScale = 0.5f;

    [Header("Tỉ lệ kích thước ảnh (1 = nguyên, 0.8 = nhỏ hơn)")]
    public float imageScaleFactor = 1.0f;

    private Dictionary<string, GameObject> spawnedWalls = new();

    async void Start()
    {
        // --- Load JSON ---
        TextAsset json = Resources.Load<TextAsset>(jsonFileName);
        if (json == null)
        {
            Debug.LogError($"❌ Không tìm thấy file {jsonFileName}.json trong Resources/");
            return;
        }

        RoomData data = JsonUtility.FromJson<RoomData>(json.text);
        if (data == null)
        {
            Debug.LogError("❌ Không đọc được dữ liệu JSON!");
            return;
        }

        Debug.Log($"📦 Spawn {data.objects?.Length ?? 0} objects + {data.images?.Length ?? 0} images...");

        // --- Spawn các đối tượng ---
        if (data.objects != null)
        {
            foreach (var obj in data.objects)
            {
                switch (obj.type)
                {
                    case "spawn":
                        HandleSpawnPoint(obj);
                        break;
                    case "wall":
                        await SpawnWallAsync(obj);
                        break;
                    case "image":
                        StartCoroutine(SpawnImage(obj));
                        break;
                }
            }
        }

        // --- Spawn floor ---
        SpawnFloor();

        Debug.Log("✅ Hoàn tất spawn phòng + sàn!");
    }

    void HandleSpawnPoint(SceneObject obj)
    {
        if (mainCamera == null) mainCamera = Camera.main;
        if (mainCamera == null)
        {
            Debug.LogWarning("⚠ Không tìm thấy Camera chính!");
            return;
        }

        Vector3 pos = new(obj.position[0], obj.position[1], obj.position[2]);
        Vector3 rot = new(obj.rotation[0], obj.rotation[1], obj.rotation[2]);
        mainCamera.transform.position = pos;
        mainCamera.transform.rotation = Quaternion.Euler(rot);

        Debug.Log($"🎥 Camera đặt tại: {pos}");
    }

    async Task SpawnWallAsync(SceneObject obj)
    {
        GameObject wall = null;

        // --- Load GLB nếu có src ---
        if (!string.IsNullOrEmpty(obj.src) && obj.src.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
        {
            string absPath = obj.src;

            if (!absPath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                string localPath = Path.Combine(Application.dataPath, "Models", Path.GetFileName(obj.src));
                if (!File.Exists(localPath))
                {
                    Debug.LogWarning($"⚠ Không tìm thấy model: {localPath}");
                    return;
                }
                absPath = "file://" + localPath;
            }

            Debug.Log($"⬇️ Đang tải GLB: {absPath}");

            var gltf = new GltfImport();
            bool success = await gltf.Load(absPath);
            if (!success)
            {
                Debug.LogError($"❌ Không load được GLB: {obj.src}");
                return;
            }

            wall = new GameObject(obj.id);
            await gltf.InstantiateMainSceneAsync(wall.transform);
        }
        else
        {
            wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = obj.id;
            wall.GetComponent<Renderer>().material.color = new Color(0.8f, 0.8f, 0.75f);
        }

        // --- Tính toán scale + vị trí tường ---
        float heightScale = wallHeightScale; // tỉ lệ chiều cao
        float originalHeight = obj.scale[1];
        float newHeight = originalHeight * heightScale;

        // Hạ tường xuống tương ứng với phần giảm
        float offsetY = (originalHeight - newHeight) / 2f;

        wall.transform.position = new Vector3(
            obj.position[0],
            obj.position[1] - offsetY,
            obj.position[2]
        );
        wall.transform.rotation = Quaternion.Euler(obj.rotation[0], obj.rotation[1], obj.rotation[2]);
        wall.transform.localScale = new Vector3(obj.scale[0], newHeight, obj.scale[2]);

        // --- Material / Texture ---
        var renderer = wall.GetComponentInChildren<Renderer>();
        if (renderer != null && !string.IsNullOrEmpty(obj.albedo))
        {
            string texPath = Path.Combine("Textures", Path.GetFileNameWithoutExtension(obj.albedo));
            Texture2D tex = Resources.Load<Texture2D>(texPath);
            if (tex != null)
            {
                renderer.material = new Material(Shader.Find("Standard"));
                renderer.material.mainTexture = tex;
            }
        }

        // --- Collider ---
        if (wall.GetComponent<Collider>() == null)
        {
            var mesh = wall.GetComponentInChildren<MeshFilter>();
            if (mesh != null)
                wall.AddComponent<MeshCollider>();
            else
                wall.AddComponent<BoxCollider>();
        }

        // --- Transparent ---
        if (obj.transparent)
        {
            wall.SetActive(false);
            Debug.Log($"👻 Ẩn tường: {obj.id}");
        }

        spawnedWalls[obj.id] = wall;
        Debug.Log($"🧱 Wall tạo: {obj.id}");
    }

    IEnumerator SpawnImage(SceneObject obj)
    {
        if (string.IsNullOrEmpty(obj.parent) || !spawnedWalls.ContainsKey(obj.parent))
        {
            Debug.LogWarning($"⚠ Ảnh {obj.id} không có wall cha hợp lệ ({obj.parent})");
            yield break;
        }

        GameObject parentWall = spawnedWalls[obj.parent];

        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = $"Image_{obj.id}";
        quad.transform.SetParent(parentWall.transform, worldPositionStays: false);

        if (obj.position != null && obj.position.Length == 3)
            quad.transform.localPosition = new Vector3(obj.position[0], obj.position[1], obj.position[2]);

        if (obj.rotation != null && obj.rotation.Length == 3)
            quad.transform.localRotation = Quaternion.Euler(obj.rotation[0], obj.rotation[1], obj.rotation[2]);

        quad.transform.localRotation *= Quaternion.Euler(0, 180, 0);

        if (obj.scale != null && obj.scale.Length == 3)
        {
            Vector3 parentScale = parentWall.transform.lossyScale;
            Vector3 desiredScale = new Vector3(obj.scale[0], obj.scale[1], obj.scale[2]);
            quad.transform.localScale = new Vector3(
                desiredScale.x / parentScale.x,
                desiredScale.y / parentScale.y,
                desiredScale.z / parentScale.z
            );

            // 🖼️ Tự scale ảnh theo chiều cao tường + hệ số imageScaleFactor
            float wallScaleY = parentWall.transform.localScale.y;
            quad.transform.localScale *= wallScaleY * imageScaleFactor;
        }

        var renderer = quad.GetComponent<Renderer>();
        renderer.material = new Material(Shader.Find("Unlit/Texture"));
        Texture2D tex = null;

        if (!string.IsNullOrEmpty(obj.src))
        {
            if (obj.src.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                using UnityWebRequest req = UnityWebRequestTexture.GetTexture(obj.src);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success)
                    tex = DownloadHandlerTexture.GetContent(req);
            }
            else
            {
                string path = Path.Combine("Sprites", Path.GetFileNameWithoutExtension(obj.src));
                Sprite sprite = Resources.Load<Sprite>(path);
                if (sprite != null) tex = sprite.texture;
            }
        }

        if (tex != null)
            renderer.material.mainTexture = tex;
        else
            renderer.material.color = Color.gray;

        Debug.Log($"🖼️ Spawn image '{obj.id}'");
    }

    // 🪵 Spawn sàn nhà mặc định
    void SpawnFloor()
    {
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Floor";

        floor.transform.position = new Vector3(0, floorY, 0);
        floor.transform.localScale = new Vector3(floorSize.x / 10f, 1, floorSize.y / 10f);

        var mat = new Material(Shader.Find("Standard"));
        mat.color = floorColor;
        floor.GetComponent<Renderer>().material = mat;

        var collider = floor.GetComponent<Collider>();
        collider.isTrigger = false;

        Debug.Log($"🪵 Spawn floor tại Y={floorY}, size={floorSize}");
    }
}
