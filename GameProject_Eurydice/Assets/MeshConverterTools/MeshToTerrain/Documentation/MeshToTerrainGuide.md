# Mesh to Terrain Converter - User Guide

## Overview
The Mesh to Terrain Converter is a powerful Unity tool that converts 3D meshes into fully functional Unity terrains. This allows you to:
- Import 3D landscape models from external software and convert them to editable terrains
- Apply terrain features like texture painting and vegetation to your imported meshes
- Take advantage of Unity's terrain optimization for large landscapes

## Quick Start
1. Select **Tools → MeshToTerrain** from the Unity menu
2. Add your mesh to the scene
3. Select the mesh in the "Mesh Object" field
4. Click "Convert to Terrain"

## Step-by-Step Instructions

### Accessing the Tool
1. In the Unity Editor, go to the top menu and select **Tools → MeshToTerrain**
2. The Mesh to Terrain converter window will open

### Basic Conversion
1. Add your mesh GameObject to the Unity scene
2. In the converter window, drag your mesh into the "Mesh Object" field
3. By default, the tool will automatically determine the appropriate terrain size based on your mesh
4. Click "Convert to Terrain" to generate a terrain from your mesh

### Key Parameters Explained

#### Terrain Settings
- **Auto-size Terrain**: When enabled, the terrain dimensions will match your mesh's bounding box
  - **Height Multiplier**: Adjusts the vertical scale of the terrain relative to the mesh height
- **Terrain Size (x, y, z)**: Manual size controls (only available when Auto-size is disabled)
- **Override Max Sculpt Height**: Sets a maximum height limit for future sculpting without changing the initial appearance
  - Enable this if you plan to add taller features to your terrain later
  - Example: A terrain with 100 unit height but 600 unit max sculpt height allows you to create mountains up to 600 units tall

#### Resolution Settings
- **Resolution**: Controls the heightmap resolution of the generated terrain
  - Higher values create more detailed terrains but require more memory
  - Recommended values:
    - Small terrains: 256-512
    - Medium terrains: 512-1024
    - Large detailed terrains: 1024-2048

#### Height Mapping
- **Height Offset**: Shifts the entire terrain up or down relative to the mesh
- **Height Scale**: Multiplies the height values, making the terrain taller or shorter
- **Falloff Power**: Controls the curve applied to height mapping:
  - Values < 1: Emphasize lower areas, compress higher areas
  - Values > 1: Emphasize higher areas, compress lower areas

#### Edge Controls
- **Edge Handling**: Controls how the terrain edges are processed:
  - **Natural**: No edge processing
  - **Flatten**: Creates flat edges at the specified height
  - **Gradual Falloff**: Gradually lowers the edges
  - **Steep Falloff**: Quickly lowers the edges
- **Edge Width**: Controls how far the edge effect extends inward (0.01-0.5)
- **Edge Height**: Sets the height of flattened edges (0-1)

#### Perimeter Controls
- **Control Outer Perimeter**: Enable to have specialized control over the terrain borders
- **Perimeter Height**: The height value at the outermost edge (0-1)
- **Perimeter Mode**:
  - **Uniform**: Same width on all sides
  - **Per Side**: Control each side separately (North, East, South, West)
  - **From Center**: Distance-based from center (corners get more effect)
- **Use Percentage**: Toggle between percentage of terrain or exact cell count

### Best Practices

#### Optimizing Mesh Preparation
- Clean up your mesh before conversion (remove unnecessary details)
- Ensure the mesh has a suitable scale for Unity
- For landscape meshes, orient them so that "up" is along the Y-axis

#### Memory Considerations
- Terrain resolution directly impacts memory usage and performance
- Start with lower resolutions for testing, increase for final output
- For large landscapes, consider splitting into multiple terrain tiles

#### Sculpting After Conversion
- If you plan to add significant height details later, enable "Override Max Sculpt Height"
- Set the max sculpt height to 2-6× your terrain height for comfortable sculpting range
- The initial appearance will remain the same, but you'll have more vertical space for sculpting

### Saving & Asset Management
- **Terrain Asset Name**: Name for your terrain asset in the project
- **Save Path**: Where to store the terrain data asset (default: Assets/TerrainMeshes)
- The converter creates a dedicated directory if it doesn't exist

### Technical Notes
- Terrain data is sampled by casting rays downward through each point in the heightmap grid
- Areas where the ray doesn't hit the mesh can be set to zero height
- The converter automatically handles proper scaling between mesh units and Unity terrain units

### Troubleshooting

#### Common Issues and Solutions

**Problem**: Terrain appears flattened or has less detail than expected  
**Solution**: Increase the Resolution setting or adjust Height Scale

**Problem**: Mesh has holes that appear in the terrain  
**Solution**: Repair the mesh in a 3D modeling application before conversion

**Problem**: Terrain is too small or large  
**Solution**: Disable Auto-size and set dimensions manually, or scale your mesh before conversion

**Problem**: Unable to sculpt high enough after conversion  
**Solution**: Enable "Override Max Sculpt Height" and set a higher value

**Problem**: Edges of the terrain have unwanted cliffs or artifacts  
**Solution**: Try different Edge Handling methods or increase Edge Width
