"""Run with Blender: blender -b Assets/Models/pokoj/fabrykaroom.blend -P tools/export_factory_room.py.
Exports geometry only; Unity uses the existing textures_2k files and URP materials.
Source blend is never saved or modified. Cameras, lights and Cycles volume boxes are excluded.
"""
import bpy
from pathlib import Path

root = Path(bpy.data.filepath).parent
bpy.ops.object.select_all(action='DESELECT')
for obj in bpy.context.scene.objects:
    if obj.type != 'MESH' or obj.name.startswith('Mgla_'):
        continue
    obj.select_set(True)
    # Mapping-node UV scale is not carried by FBX materials. Apply it to exported UVs.
    if obj.data.uv_layers:
        obj.data = obj.data.copy()
        for poly in obj.data.polygons:
            mat = obj.material_slots[poly.material_index].material if obj.material_slots else None
            mapping = next((n for n in mat.node_tree.nodes if n.type == 'MAPPING'), None) if mat and mat.use_nodes else None
            if mapping:
                scale = mapping.inputs['Scale'].default_value
                offset = mapping.inputs['Location'].default_value
                for idx in poly.loop_indices:
                    uv = obj.data.uv_layers.active.data[idx].uv
                    uv.x = uv.x * scale.x + offset.x
                    uv.y = uv.y * scale.y + offset.y
bpy.ops.export_scene.fbx(filepath=str(root / 'fabrykaroom.fbx'), use_selection=True,
                        object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
                        apply_unit_scale=True, use_mesh_modifiers=True, bake_anim=False,
                        path_mode='STRIP', add_leaf_bones=False)
print('Exported factory room geometry to', root / 'fabrykaroom.fbx')
