#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.IO;

namespace MeshConverterTools 
{
    /// <summary>
    /// Converts mesh objects into Unity terrain objects.
    /// This tool samples mesh height data and generates a corresponding terrain.
    /// 
    /// Created by IGH - EasyMesh Converter
    /// Last updated: 2025
    /// </summary>
    public class MeshToTerrainConverter : EditorWindow
    {
        // Core settings
        private GameObject meshObject;
        private int resolution = 512;  // Higher values = more detailed terrain but slower processing
        private string terrainAssetName = "GeneratedTerrain"; 
        private string savePath = "Assets/TerrainMeshes"; // Feel free to change this default path
        private bool showSavePathOptions = false;
        private Vector3 terrainSize = new Vector3(500, 100, 500);
        private bool preserveMesh = true;  // Keep the original mesh after conversion
        
        // Set this to false if you want areas outside the mesh to inherit nearby heights
        private bool zeroHeightOutsideMesh = true;
        
        // Height control - tweak these to adjust how the terrain heights are calculated
        private float heightOffset = 0f;    // Shifts the entire terrain up/down
        private float heightScale = 1f;     // Multiplies heights - higher value = taller terrain
        private float falloffExponent = 1f; // Controls the curve applied to height values
        
        // Auto-sizing makes the terrain match the mesh's dimensions
        private bool autoSizeTerrain = true;
        private float heightMultiplier = 1.0f;  // Multiplies just the Y axis when auto-sizing
        
        // Maximum sculpt height - allows for taller terrain sculpting without changing initial appearance
        private bool useCustomSculptHeight = false;
        private float maxSculptHeight = 600f; // How high you can sculpt - adjust as needed
        
        // Edge handling - controls how the terrain borders are processed
        private enum EdgeHandling
        {
            Natural,         // No special handling
            Flatten,         // Makes edges flat at specified height
            GradualFalloff,  // Gradually lowers edges (sqrt curve)
            SteepFalloff     // Quickly lowers edges (square curve) 
        }
        private EdgeHandling edgeHandlingMode = EdgeHandling.Natural;
        private float edgeWidth = 0.2f;   // How far from the edge the effect extends (0-0.5)
        private float edgeHeight = 0.0f;  // Target height for flattened edges
        
        // Perimeter controls - for advanced edge customization
        private bool controlOuterPerimeter = false;
        private float outerPerimeterHeight = 0.0f;  // Height at the outer edge
        private int outerPerimeterSize = 3;         // Width in cells when not using percentage
        private bool applyPerimeterSmoothing = true; // Softens the transition
        private bool usePercentageForPerimeter = true;
        private float perimeterRangePercentage = 5f; // 5% of terrain width/height
        
        // Different modes for applying perimeter effects
        private enum PerimeterMode
        {
            Uniform,    // Same size on all sides
            PerSide,    // Control each side separately (N,E,S,W)
            FromCenter  // Distance-based from center (corners get more effect)
        }
        private PerimeterMode perimeterMode = PerimeterMode.Uniform;
        
        // Individual side controls - only used with PerSide mode
        private float northPerimeterSize = 5f;  // % or cells depending on usePercentageForPerimeter
        private float eastPerimeterSize = 5f;
        private float southPerimeterSize = 5f;
        private float westPerimeterSize = 5f;

        // Open the tool window from Unity's menu
        [MenuItem("Tools/MeshToTerrain")]
        public static void ShowWindow()
        {
            GetWindow<MeshToTerrainConverter>("Mesh To Terrain");
        }

        // Draw the UI
        private void OnGUI()
        {
            GUILayout.Label("Convert Mesh to Terrain", EditorStyles.boldLabel);
            
            EditorGUILayout.Space();
            
            // Store the previous mesh object reference to detect changes
            GameObject prevMeshObject = meshObject;
            
            // Mesh selection field
            meshObject = (GameObject)EditorGUILayout.ObjectField("Mesh Object", meshObject, typeof(GameObject), true);
            
            // If the mesh object changed, update auto size
            if (meshObject != prevMeshObject && meshObject != null && autoSizeTerrain)
            {
                UpdateTerrainSizeFromMesh();
            }

            DrawSettingsGUI();
            DrawPerimeterControls();
            DrawConversionButton();
        }

        // Draw the main settings section
        private void DrawSettingsGUI()
        {
            EditorGUILayout.Space();
            GUILayout.Label("Terrain Settings", EditorStyles.boldLabel);
            
            autoSizeTerrain = EditorGUILayout.Toggle("Auto-size Terrain", autoSizeTerrain);
            
            if (autoSizeTerrain)
            {
                heightMultiplier = EditorGUILayout.Slider("Height Multiplier", heightMultiplier, 0.1f, 3.0f);
                EditorGUI.BeginDisabledGroup(true);
                EditorGUILayout.Vector3Field("Terrain Size (x, y, z)", terrainSize);
                EditorGUI.EndDisabledGroup();
            }
            else
            {
                terrainSize = EditorGUILayout.Vector3Field("Terrain Size (x, y, z)", terrainSize);
            }
            
            // Add custom sculpt height option
            useCustomSculptHeight = EditorGUILayout.Toggle("Override Max Sculpt Height", useCustomSculptHeight);
            if (useCustomSculptHeight)
            {
                maxSculptHeight = EditorGUILayout.FloatField("Max Sculpt Height", maxSculptHeight);
                EditorGUILayout.HelpBox("This sets how high you can sculpt the terrain after creation. Increase this value if you need to create taller features later.", MessageType.Info);
            }
            
            resolution = EditorGUILayout.IntSlider("Resolution", resolution, 32, 2048);
            preserveMesh = EditorGUILayout.Toggle("Preserve Original Mesh", preserveMesh);
            
            EditorGUILayout.Space();
            GUILayout.Label("Height Mapping", EditorStyles.boldLabel);
            heightOffset = EditorGUILayout.Slider("Height Offset", heightOffset, -1f, 1f);
            heightScale = EditorGUILayout.Slider("Height Scale", heightScale, 0.1f, 2f);
            falloffExponent = EditorGUILayout.Slider("Falloff Power", falloffExponent, 0.1f, 4f);
        }

        // Draw the perimeter and edge control UI
        private void DrawPerimeterControls()
        {
            EditorGUILayout.Space();
            GUILayout.Label("Edge Control", EditorStyles.boldLabel);
            edgeHandlingMode = (EdgeHandling)EditorGUILayout.EnumPopup("Edge Handling", edgeHandlingMode);
            if (edgeHandlingMode != EdgeHandling.Natural)
            {
                edgeWidth = EditorGUILayout.Slider("Edge Width", edgeWidth, 0.01f, 0.5f);
                if (edgeHandlingMode == EdgeHandling.Flatten)
                {
                    edgeHeight = EditorGUILayout.Slider("Edge Height", edgeHeight, 0f, 1f);
                }
            }
            
            EditorGUILayout.Space();
            GUILayout.Label("Outer Perimeter Control", EditorStyles.boldLabel);
            controlOuterPerimeter = EditorGUILayout.Toggle("Control Outer Perimeter", controlOuterPerimeter);
            if (controlOuterPerimeter)
            {
                outerPerimeterHeight = EditorGUILayout.Slider("Perimeter Height", outerPerimeterHeight, 0f, 1f);
                perimeterMode = (PerimeterMode)EditorGUILayout.EnumPopup("Perimeter Mode", perimeterMode);
                usePercentageForPerimeter = EditorGUILayout.Toggle("Use Percentage", usePercentageForPerimeter);
                if (usePercentageForPerimeter)
                {
                    switch (perimeterMode)
                    {
                        case PerimeterMode.Uniform:
                            perimeterRangePercentage = EditorGUILayout.Slider("Perimeter Size (%)", perimeterRangePercentage, 1f, 25f);
                            int cells = Mathf.RoundToInt(perimeterRangePercentage / 100f * resolution);
                            EditorGUILayout.LabelField($"Equivalent to {cells} cells");
                            break;
                        case PerimeterMode.PerSide:
                            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                            northPerimeterSize = EditorGUILayout.Slider("North Side (%)", northPerimeterSize, 1f, 25f);
                            eastPerimeterSize = EditorGUILayout.Slider("East Side (%)", eastPerimeterSize, 1f, 25f);
                            southPerimeterSize = EditorGUILayout.Slider("South Side (%)", southPerimeterSize, 1f, 25f);
                            westPerimeterSize = EditorGUILayout.Slider("West Side (%)", westPerimeterSize, 1f, 25f);
                            EditorGUILayout.EndVertical();
                            break;
                        case PerimeterMode.FromCenter:
                            perimeterRangePercentage = EditorGUILayout.Slider("Distance From Edge (%)", perimeterRangePercentage, 1f, 25f);
                            EditorGUILayout.HelpBox("This mode extends the perimeter effect from each edge toward the center. Corners will have more effect.", MessageType.Info);
                            break;
                    }
                }
                else
                {
                    switch (perimeterMode)
                    {
                        case PerimeterMode.Uniform:
                            outerPerimeterSize = EditorGUILayout.IntSlider("Perimeter Size (cells)", outerPerimeterSize, 1, Mathf.Max(20, resolution / 10));
                            break;
                        case PerimeterMode.PerSide:
                            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                            int northCells = Mathf.RoundToInt(northPerimeterSize / 100f * resolution);
                            int eastCells = Mathf.RoundToInt(eastPerimeterSize / 100f * resolution);
                            int southCells = Mathf.RoundToInt(southPerimeterSize / 100f * resolution);
                            int westCells = Mathf.RoundToInt(westPerimeterSize / 100f * resolution);
                            northCells = EditorGUILayout.IntSlider("North Side (cells)", northCells, 1, Mathf.Max(20, resolution / 10));
                            eastCells = EditorGUILayout.IntSlider("East Side (cells)", eastCells, 1, Mathf.Max(20, resolution / 10));
                            southCells = EditorGUILayout.IntSlider("South Side (cells)", southCells, 1, Mathf.Max(20, resolution / 10));
                            westCells = EditorGUILayout.IntSlider("West Side (cells)", westCells, 1, Mathf.Max(20, resolution / 10));
                            northPerimeterSize = 100f * northCells / resolution;
                            eastPerimeterSize = 100f * eastCells / resolution;
                            southPerimeterSize = 100f * southCells / resolution;
                            westPerimeterSize = 100f * westCells / resolution;
                            EditorGUILayout.EndVertical();
                            break;
                        case PerimeterMode.FromCenter:
                            outerPerimeterSize = EditorGUILayout.IntSlider("Distance From Edge (cells)", outerPerimeterSize, 1, Mathf.Max(20, resolution / 10));
                            break;
                    }
                }
                applyPerimeterSmoothing = EditorGUILayout.Toggle("Smooth Perimeter Transition", applyPerimeterSmoothing);
                Rect previewRect = EditorGUILayout.GetControlRect(false, 100);
                DrawPerimeterPreview(previewRect);
            }
            EditorGUILayout.Space();
            Rect curveRect = EditorGUILayout.GetControlRect(false, 50);
            DrawFalloffPreview(curveRect);
        }

        // Draw the conversion button and asset name fields
        private void DrawConversionButton()
        {
            EditorGUILayout.Space();
            
            // Add terrain asset name field
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel("Terrain Asset Name");
            terrainAssetName = EditorGUILayout.TextField(terrainAssetName);
            EditorGUILayout.EndHorizontal();
            
            if (string.IsNullOrWhiteSpace(terrainAssetName))
            {
                EditorGUILayout.HelpBox("Please enter a valid terrain asset name.", MessageType.Warning);
            }
            
            // Add save path options
            showSavePathOptions = EditorGUILayout.Foldout(showSavePathOptions, "Save Path Options");
            if (showSavePathOptions)
            {
                EditorGUI.indentLevel++;
                savePath = EditorGUILayout.TextField("Save Path:", savePath);
                EditorGUILayout.HelpBox("Path should start with 'Assets/'", MessageType.Info);
                EditorGUI.indentLevel--;
            }
            
            EditorGUILayout.Space();
            EditorGUI.BeginDisabledGroup(meshObject == null || string.IsNullOrWhiteSpace(terrainAssetName));
            if (GUILayout.Button("Convert to Terrain"))
            {
                ConvertMeshToTerrain();
            }
            EditorGUI.EndDisabledGroup();
            EditorGUILayout.HelpBox("Select a mesh object and click 'Convert to Terrain' to generate a terrain based on the mesh geometry.", MessageType.Info);
        }

        // When auto-sizing, update terrain size based on mesh bounds
        private void UpdateTerrainSizeFromMesh()
        {
            if (meshObject == null) return;
            MeshFilter meshFilter = meshObject.GetComponentInChildren<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null) return;
            Bounds bounds = CalculateMeshBounds(meshFilter.sharedMesh, meshObject.transform);
            terrainSize = new Vector3(
                bounds.size.x,
                bounds.size.y * heightMultiplier,
                bounds.size.z
            );
        }

        // Draw the graph showing how falloff is applied
        private void DrawFalloffPreview(Rect rect)
        {
            Handles.color = Color.gray;
            Handles.DrawLine(new Vector3(rect.x, rect.y + rect.height), new Vector3(rect.x + rect.width, rect.y + rect.height));
            Handles.DrawLine(new Vector3(rect.x, rect.y), new Vector3(rect.x, rect.y + rect.height));
            Handles.color = Color.green;
            int segments = 20;
            Vector3 prevPoint = Vector3.zero;
            for (int i = 0; i <= segments; i++)
            {
                float t = (float)i / segments;
                float value = ApplyFalloff(t, heightOffset, heightScale, falloffExponent);
                value = Mathf.Clamp01(value);
                Vector3 point = new Vector3(
                    rect.x + rect.width * t,
                    rect.y + rect.height - (rect.height * value),
                    0
                );
                if (i > 0)
                    Handles.DrawLine(prevPoint, point);
                prevPoint = point;
            }
            Handles.color = Color.white;
        }

        // Show a preview of how perimeter settings will affect the terrain
        private void DrawPerimeterPreview(Rect rect)
        {
            if (!controlOuterPerimeter) return;
            EditorGUI.DrawRect(rect, new Color(0.2f, 0.2f, 0.2f));
            int northPixels, eastPixels, southPixels, westPixels;
            if (usePercentageForPerimeter)
            {
                switch (perimeterMode)
                {
                    case PerimeterMode.Uniform:
                        float percentSize = perimeterRangePercentage / 100f;
                        northPixels = eastPixels = southPixels = westPixels = Mathf.RoundToInt(percentSize * rect.height);
                        break;
                    case PerimeterMode.PerSide:
                        northPixels = Mathf.RoundToInt(northPerimeterSize / 100f * rect.height);
                        eastPixels = Mathf.RoundToInt(eastPerimeterSize / 100f * rect.width);
                        southPixels = Mathf.RoundToInt(southPerimeterSize / 100f * rect.height);
                        westPixels = Mathf.RoundToInt(westPerimeterSize / 100f * rect.width);
                        break;
                    case PerimeterMode.FromCenter:
                        float centerPercent = perimeterRangePercentage / 100f;
                        northPixels = eastPixels = southPixels = westPixels = Mathf.RoundToInt(centerPercent * Mathf.Min(rect.height, rect.width));
                        break;
                    default:
                        northPixels = eastPixels = southPixels = westPixels = 10;
                        break;
                }
            }
            else
            {
                float cellFraction = outerPerimeterSize / (float)resolution;
                northPixels = southPixels = Mathf.RoundToInt(cellFraction * rect.height);
                eastPixels = westPixels = Mathf.RoundToInt(cellFraction * rect.width);
                if (perimeterMode == PerimeterMode.PerSide)
                {
                    northPixels = Mathf.RoundToInt(northPerimeterSize / 100f * rect.height);
                    eastPixels = Mathf.RoundToInt(eastPerimeterSize / 100f * rect.width);
                    southPixels = Mathf.RoundToInt(southPerimeterSize / 100f * rect.height);
                    westPixels = Mathf.RoundToInt(westPerimeterSize / 100f * rect.width);
                }
            }
            Color borderColor = new Color(0.4f, 0.8f, 0.4f, 0.5f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, northPixels), borderColor);
            EditorGUI.DrawRect(new Rect(rect.x + rect.width - eastPixels, rect.y, eastPixels, rect.height), borderColor);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + rect.height - southPixels, rect.width, southPixels), borderColor);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, westPixels, rect.height), borderColor);
            Handles.color = Color.white;
            Handles.DrawLine(new Vector3(rect.x, rect.y), new Vector3(rect.x + rect.width, rect.y));
            Handles.DrawLine(new Vector3(rect.x + rect.width, rect.y), new Vector3(rect.x + rect.width, rect.y + rect.height));
            Handles.DrawLine(new Vector3(rect.x + rect.width, rect.y + rect.height), new Vector3(rect.x, rect.y + rect.height));
            Handles.DrawLine(new Vector3(rect.x, rect.y + rect.height), new Vector3(rect.x, rect.y));
            EditorGUI.LabelField(rect, "Perimeter Preview", new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } });
        }

        // The main conversion function - turns the selected mesh into a terrain
        private void ConvertMeshToTerrain()
        {
            if (meshObject == null)
            {
                EditorUtility.DisplayDialog("Error", "Please select a mesh object first.", "OK");
                return;
            }
            
            // Basic validation checks
            MeshFilter meshFilter = meshObject.GetComponentInChildren<MeshFilter>();
            if (meshFilter == null || meshFilter.sharedMesh == null)
            {
                EditorUtility.DisplayDialog("Error", "Selected object doesn't contain a valid mesh.", "OK");
                return;
            }
            
            // Auto-size if enabled
            if (autoSizeTerrain)
            {
                UpdateTerrainSizeFromMesh();
            }
            
            // Create the terrain data asset
            TerrainData terrainData = new TerrainData();
            
            // Make sure we have a valid save path
            if (!savePath.StartsWith("Assets/"))
            {
                savePath = "Assets/TerrainMeshes";
            }
            
            // Create directories if they don't exist
            EnsureDirectoryExists(savePath);
            
            string assetPath = $"{savePath}/{terrainAssetName}.asset";
            
            // Check for existing asset with the same name
            if (System.IO.File.Exists(assetPath))
            {
                if (!EditorUtility.DisplayDialog("Asset Already Exists", 
                    $"An asset named '{terrainAssetName}' already exists. Do you want to overwrite it?", 
                    "Overwrite", "Cancel"))
                {
                    return;
                }
            }
            
            // Create the terrain data asset
            AssetDatabase.CreateAsset(terrainData, assetPath);
            terrainData.heightmapResolution = resolution;
            
            // Process the mesh to extract height data
            Mesh mesh = meshFilter.sharedMesh;
            Vector3[] vertices = mesh.vertices;
            
            // Transform vertices to world space
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = meshObject.transform.TransformPoint(vertices[i]);
            }
            
            // Create the height array that will be used for the terrain
            float[,] heights = new float[resolution, resolution];
            Bounds bounds = CalculateMeshBounds(mesh, meshObject.transform);
            
            // Sample the mesh at each point in our grid
            // This is the most computationally expensive part
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    // Calculate the sample position in world space
                    float xCoord = x / (float)(resolution - 1);
                    float zCoord = y / (float)(resolution - 1);
                    Vector3 worldPos = new Vector3(
                        bounds.min.x + xCoord * bounds.size.x,
                        0,
                        bounds.min.z + zCoord * bounds.size.z
                    );
                    
                    // Cast a ray down to find mesh height at this point
                    bool hitMesh;
                    float height = SampleHeight(worldPos, bounds.max.y + 100, vertices, mesh.triangles, out hitMesh);
                    float normalizedHeight;
                    
                    // Handle areas outside the mesh
                    if (zeroHeightOutsideMesh && !hitMesh)
                    {
                        normalizedHeight = 0f;
                    }
                    else
                    {
                        // Normalize height between 0-1 based on mesh bounds
                        normalizedHeight = Mathf.InverseLerp(bounds.min.y, bounds.max.y, height);
                        normalizedHeight = ApplyFalloff(normalizedHeight, heightOffset, heightScale, falloffExponent);
                    }
                    
                    // Apply edge handling - smooths or flattens the terrain edges
                    if (edgeHandlingMode != EdgeHandling.Natural)
                    {
                        float edgeX = Mathf.Min(xCoord, 1 - xCoord) / edgeWidth;
                        float edgeZ = Mathf.Min(zCoord, 1 - zCoord) / edgeWidth;
                        float edgeFactor = Mathf.Min(edgeX, edgeZ);
                        edgeFactor = Mathf.Clamp01(edgeFactor);
                        switch (edgeHandlingMode)
                        {
                            case EdgeHandling.Flatten:
                                normalizedHeight = Mathf.Lerp(edgeHeight, normalizedHeight, edgeFactor);
                                break;
                            case EdgeHandling.GradualFalloff:
                                normalizedHeight *= Mathf.Sqrt(edgeFactor);
                                break;
                            case EdgeHandling.SteepFalloff:
                                normalizedHeight *= edgeFactor * edgeFactor;
                                break;
                        }
                    }
                    
                    // Apply perimeter effects if enabled
                    if (controlOuterPerimeter)
                    {
                        float perimeterFactor = 1.0f;
                        switch (perimeterMode)
                        {
                            case PerimeterMode.Uniform:
                                int distFromEdgeX = Mathf.Min(x, resolution - 1 - x);
                                int distFromEdgeZ = Mathf.Min(y, resolution - 1 - y);
                                int distFromEdge = Mathf.Min(distFromEdgeX, distFromEdgeZ);
                                int perimeterCells = usePercentageForPerimeter ? Mathf.RoundToInt(perimeterRangePercentage / 100f * resolution) : outerPerimeterSize;
                                if (distFromEdge < perimeterCells)
                                {
                                    perimeterFactor = distFromEdge / (float)(perimeterCells);
                                }
                                break;
                            case PerimeterMode.PerSide:
                                int northSize = usePercentageForPerimeter ? Mathf.RoundToInt(northPerimeterSize / 100f * resolution) : Mathf.RoundToInt(northPerimeterSize / 100f * resolution);
                                int eastSize = usePercentageForPerimeter ? Mathf.RoundToInt(eastPerimeterSize / 100f * resolution) : Mathf.RoundToInt(eastPerimeterSize / 100f * resolution);
                                int southSize = usePercentageForPerimeter ? Mathf.RoundToInt(southPerimeterSize / 100f * resolution) : Mathf.RoundToInt(southPerimeterSize / 100f * resolution);
                                int westSize = usePercentageForPerimeter ? Mathf.RoundToInt(westPerimeterSize / 100f * resolution) : Mathf.RoundToInt(westPerimeterSize / 100f * resolution);
                                float northFactor = 1.0f;
                                if (y < northSize) northFactor = y / (float)northSize;
                                float eastFactor = 1.0f;
                                if (x >= resolution - eastSize) eastFactor = (resolution - 1 - x) / (float)eastSize;
                                float southFactor = 1.0f;
                                if (y >= resolution - southSize) southFactor = (resolution - 1 - y) / (float)southSize;
                                float westFactor = 1.0f;
                                if (x < westSize) westFactor = x / (float)westSize;
                                perimeterFactor = Mathf.Min(northFactor, eastFactor, southFactor, westFactor);
                                break;
                            case PerimeterMode.FromCenter:
                                float normalizedX = (x / (float)(resolution - 1)) * 2 - 1;
                                float normalizedZ = (y / (float)(resolution - 1)) * 2 - 1;
                                float distanceFromCenter = Mathf.Sqrt(normalizedX * normalizedX + normalizedZ * normalizedZ) / Mathf.Sqrt(2);
                                float threshold = usePercentageForPerimeter ? 1.0f - (perimeterRangePercentage / 100f) : 1.0f - (outerPerimeterSize / (float)resolution);
                                if (distanceFromCenter > threshold)
                                {
                                    perimeterFactor = (1.0f - distanceFromCenter) / (1.0f - threshold);
                                }
                                break;
                        }
                        if (applyPerimeterSmoothing && perimeterFactor < 1.0f)
                        {
                            perimeterFactor = perimeterFactor * perimeterFactor * (3f - 2f * perimeterFactor);
                        }
                        normalizedHeight = Mathf.Lerp(outerPerimeterHeight, normalizedHeight, Mathf.Clamp01(perimeterFactor));
                    }
                    
                    heights[y, x] = Mathf.Clamp01(normalizedHeight);
                }
            }
            
            // Handle custom sculpting height if needed
            if (useCustomSculptHeight && maxSculptHeight > terrainSize.y)
            {
                // Scale down heights to maintain visual appearance while allowing taller sculpting
                float heightScale = terrainSize.y / maxSculptHeight;
                
                // Adjust all heights by the scale factor
                for (int y = 0; y < resolution; y++)
                {
                    for (int x = 0; x < resolution; x++)
                    {
                        heights[y, x] *= heightScale;
                    }
                }
                
                // Change the terrain's max height while preserving XZ dimensions
                Vector3 sculptableSize = terrainSize;
                sculptableSize.y = maxSculptHeight;
                terrainData.size = sculptableSize;
                
                Debug.Log($"Terrain created with base size {terrainSize.x}x{terrainSize.y}x{terrainSize.z}");
                Debug.Log($"Max sculpt height set to {maxSculptHeight} - initial heights scaled to preserve visual appearance");
            }
            else
            {
                // Use the standard terrain size
                terrainData.size = terrainSize;
            }
            
            // Apply heights to the terrain
            terrainData.SetHeights(0, 0, heights);
            
            // Create the actual GameObject with the Terrain component
            GameObject terrainObject = Terrain.CreateTerrainGameObject(terrainData);
            terrainObject.name = "Generated Terrain";
            
            // Position the terrain at the same location as the mesh
            terrainObject.transform.position = new Vector3(
                bounds.min.x,
                bounds.min.y,
                bounds.min.z
            );
            
            // Optionally remove the original mesh
            if (!preserveMesh)
            {
                DestroyImmediate(meshObject);
            }
            
            // Show success message
            string message = "Terrain has been generated successfully!";
            if (useCustomSculptHeight && maxSculptHeight > terrainSize.y)
            {
                message += $"\nInitial terrain height: {terrainSize.y}";
                message += $"\nMax sculpt height: {maxSculptHeight}";
            }
            
            EditorUtility.DisplayDialog("Success", message, "OK");
            Selection.activeGameObject = terrainObject;
        }

        // Creates all folders in the specified path if they don't exist
        private void EnsureDirectoryExists(string path)
        {
            // Remove "Assets/" from the beginning
            string relativePath = path.Replace("Assets/", "");
            
            // Split the path into folders
            string[] folders = relativePath.Split('/');
            
            // Start from Assets folder
            string currentPath = "Assets";
            
            // Create each folder in sequence if it doesn't exist
            foreach (string folder in folders)
            {
                if (string.IsNullOrEmpty(folder)) continue;
                
                string folderPath = Path.Combine(currentPath, folder);
                if (!Directory.Exists(folderPath))
                {
                    string parentFolder = Path.GetDirectoryName(folderPath).Replace("\\", "/");
                    string newFolderName = Path.GetFileName(folderPath);
                    AssetDatabase.CreateFolder(parentFolder, newFolderName);
                }
                currentPath = folderPath;
            }
        }

        // Applies falloff curve to height values
        private float ApplyFalloff(float value, float offset, float scale, float exponent)
        {
            value = (value + offset) * scale;
            if (exponent != 1.0f)
            {
                if (value > 0)
                    value = Mathf.Pow(value, exponent);
                else
                    value = -Mathf.Pow(-value, exponent);
            }
            return value;
        }

        // Calculate the bounds of a mesh in world space
        private Bounds CalculateMeshBounds(Mesh mesh, Transform transform)
        {
            Vector3[] vertices = mesh.vertices;
            if (vertices.Length == 0) return new Bounds(Vector3.zero, Vector3.zero);
            Vector3 min = transform.TransformPoint(vertices[0]);
            Vector3 max = min;
            for (int i = 1; i < vertices.Length; i++)
            {
                Vector3 worldVertex = transform.TransformPoint(vertices[i]);
                min = Vector3.Min(min, worldVertex);
                max = Vector3.Max(max, worldVertex);
            }
            return new Bounds((min + max) / 2f, max - min);
        }

        // Samples the height of the mesh at a specific world position
        // Uses ray casting to find where a vertical ray hits the mesh
        private float SampleHeight(Vector3 position, float rayOriginHeight, Vector3[] vertices, int[] triangles, out bool hitMesh)
        {
            Vector3 rayOrigin = new Vector3(position.x, rayOriginHeight, position.z);
            Vector3 rayDirection = Vector3.down;
            float maxHeight = Mathf.NegativeInfinity;
            hitMesh = false;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 v1 = vertices[triangles[i]];
                Vector3 v2 = vertices[triangles[i + 1]];
                Vector3 v3 = vertices[triangles[i + 2]];
                if (RayIntersectsTriangle(rayOrigin, rayDirection, v1, v2, v3, out float t))
                {
                    float height = rayOrigin.y - t;
                    maxHeight = Mathf.Max(maxHeight, height);
                    hitMesh = true;
                }
            }
            if (maxHeight == Mathf.NegativeInfinity)
            {
                return 0;
            }
            return maxHeight;
        }

        // Möller–Trumbore ray-triangle intersection algorithm
        // Efficiently checks if a ray intersects with a triangle in 3D space
        private bool RayIntersectsTriangle(Vector3 rayOrigin, Vector3 rayDirection, Vector3 v1, Vector3 v2, Vector3 v3, out float t)
        {
            t = 0;
            Vector3 edge1 = v2 - v1;
            Vector3 edge2 = v3 - v1;
            Vector3 pvec = Vector3.Cross(rayDirection, edge2);
            float det = Vector3.Dot(edge1, pvec);
            if (det < Mathf.Epsilon)
            {
                return false;
            }
            float invDet = 1 / det;
            Vector3 tvec = rayOrigin - v1;
            float u = Vector3.Dot(tvec, pvec) * invDet;
            if (u < 0 || u > 1)
            {
                return false;
            }
            Vector3 qvec = Vector3.Cross(tvec, edge1);
            float v = Vector3.Dot(rayDirection, qvec) * invDet;
            if (v < 0 || u + v > 1)
            {
                return false;
            }
            t = Vector3.Dot(edge2, qvec) * invDet;
            return t > 0;
        }
    }
}
#endif
