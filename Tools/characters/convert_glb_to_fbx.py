# Converts the Mesh2Motion human (CC0) and its animations from .glb to .fbx for Unity.
# Run with Blender 4.4+ in the background:
#   blender -b --factory-startup --python convert_glb_to_fbx.py -- <model.glb> <animations dir> <output dir>
# Animation .glb files must be uncompressed first (decompress_meshopt.mjs).
# Writes RepoCityHuman.fbx (mesh + skeleton) and Anim_<name>.fbx (skeleton + one animation each),
# and prints a JSON report of what it found.

import bpy
import json
import os
import sys
import traceback

argv = sys.argv[sys.argv.index("--") + 1:]
model_path, anim_dir, out_dir = argv[0], argv[1], argv[2]
os.makedirs(out_dir, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def describe():
    info = {"objects": [], "actions": [a.name for a in bpy.data.actions]}
    for o in bpy.data.objects:
        d = {"name": o.name, "type": o.type}
        if o.type == 'ARMATURE':
            d["bones"] = len(o.data.bones)
            d["bone_names"] = [b.name for b in o.data.bones][:80]
            ad = o.animation_data
            d["action"] = ad.action.name if ad and ad.action else None
        if o.type == 'MESH':
            d["verts"] = len(o.data.vertices)
            d["uv_layers"] = [uv.name for uv in o.data.uv_layers]
            d["parent"] = o.parent.name if o.parent else None
            d["dimensions"] = [round(v, 3) for v in o.dimensions]
        info["objects"].append(d)
    return info


def export_fbx(path, with_anim, types):
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types=types,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',
        axis_forward='-Z', axis_up='Y', add_leaf_bones=False,
        bake_anim=with_anim, bake_anim_use_all_actions=False,
        bake_anim_use_nla_strips=False, bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0, mesh_smooth_type='FACE')


report = {}

try:
    reset()
    bpy.ops.import_scene.gltf(filepath=model_path)
    # Keep only the armature and the meshes it deforms (model.glb also carries a helper sphere).
    for o in list(bpy.data.objects):
        if o.type == 'MESH' and (o.parent is None or o.parent.type != 'ARMATURE'):
            bpy.data.objects.remove(o, do_unlink=True)
    report["model"] = describe()
    export_fbx(os.path.join(out_dir, "RepoCityHuman.fbx"), False, {'ARMATURE', 'MESH'})
except Exception:
    report["model"] = {"error": traceback.format_exc(limit=2)}

for f in sorted(os.listdir(anim_dir)):
    if not f.lower().endswith(".glb"):
        continue
    name = os.path.splitext(f)[0]
    try:
        reset()
        bpy.ops.import_scene.gltf(filepath=os.path.join(anim_dir, f))
        info = describe()
        arm = next((o for o in bpy.data.objects if o.type == 'ARMATURE'), None)
        if arm is not None and bpy.data.actions:
            if arm.animation_data is None:
                arm.animation_data_create()
            if arm.animation_data.action is None:
                arm.animation_data.action = bpy.data.actions[0]
            act = arm.animation_data.action
            act.name = name
            start, end = act.frame_range
            bpy.context.scene.frame_start = int(start)
            bpy.context.scene.frame_end = int(end)
            info["frames"] = [start, end]
            info["fps"] = bpy.context.scene.render.fps
        report[name] = info
        export_fbx(os.path.join(out_dir, "Anim_" + name + ".fbx"), True, {'ARMATURE'})
    except Exception:
        report[name] = {"error": traceback.format_exc(limit=2)}

print("REPORT_JSON:" + json.dumps(report))
