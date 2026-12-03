"""从建模曲面生成可编辑工程和 14 份近端原点的部件 FBX。"""

import argparse
from collections import defaultdict
import json
from pathlib import Path
import sys

import bpy
from mathutils import Matrix, Vector

SOURCE = Path(__file__).resolve().parent
sys.path.insert(0, str(SOURCE))
sys.dont_write_bytecode = True

from palette import PALETTE


def point(x, y, z):
    return Vector((x / 1000, -z / 1000, y / 1000))


def assembly():
    pelvis = point(0, 963.242, 42.174)
    body = point(0, 1090.307, 40.139)
    neck = point(0, 1401.208, 24.436)
    parts = {"身体": (body, neck, None), "头": (neck, point(0, 1650, 24.436), "身体")}
    markers = {"盆骨装配原点": ("身体", pelvis)}
    for side, sign in (("左", -1), ("右", 1)):
        shoulder = point(sign * 112.273, 1321.895, -5.562)
        elbow = point(sign * 292.041, 1174.659, -10.438)
        wrist = point(sign * 445.181, 1049.218, -1.393)
        fingertip = point(sign * 572.860, 957.913, -3.881)
        hip = point(sign * 83.352, 963.242, 42.174)
        knee = point(sign * 56.250, 531.267, 25.534)
        ankle = point(sign * 39.867, 80.560, -12.077)
        sole = point(sign * 39.867, 0, -12.077)
        ball = point(sign * 43.565, 27.625, 93.822)
        parts.update({
            side + "上臂": (shoulder, elbow, "身体"),
            side + "前臂": (elbow, wrist, side + "上臂"),
            side + "手": (wrist, fingertip, side + "前臂"),
            side + "大腿": (hip, knee, "身体"),
            side + "小腿": (knee, ankle, side + "大腿"),
            side + "脚": (ankle, ball, side + "小腿"),
        })
        markers[side + "足底"] = (side + "脚", sole)
        markers[side + "前掌"] = (side + "脚", ball)
        markers[side + "中指尖"] = (side + "手", fingertip)
    return parts, markers


def set_selected(objects):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


def add_missing_uvs(objects):
    missing = [obj for obj in objects if len(obj.data.uv_layers) == 0]
    if not missing:
        return
    set_selected(missing)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(island_margin=0.008, scale_to_bounds=True)
    bpy.ops.object.mode_set(mode='OBJECT')


def regroup(parts):
    meshes = defaultdict(list)
    model_collection = bpy.data.collections.new("紫白机器人｜分件曲面")
    bpy.context.scene.collection.children.link(model_collection)
    sections = {}
    for part in parts:
        section = bpy.data.collections.new(part)
        model_collection.children.link(section)
        sections[part] = section
    for obj in list(bpy.context.scene.objects):
        if obj.type != 'MESH':
            continue
        part = obj.get("部件")
        if part not in parts:
            raise ValueError(f"网格“{obj.name}”缺少有效的部件分类")
        if not obj.data.polygons or not obj.data.materials:
            raise ValueError(f"网格“{obj.name}”缺少面或者材质")
        old_collections = list(obj.users_collection)
        sections[part].objects.link(obj)
        for collection in old_collections:
            collection.objects.unlink(obj)
        meshes[part].append(obj)
    if set(parts) != set(meshes):
        raise ValueError(f"缺少部件网格：{set(parts) - set(meshes)}")
    return meshes


def render_group(part, name):
    if part == "头":
        if name.startswith(("发盔", "额", "青蓝额灯", "冷白额带")):
            return "紫发盔与额灯"
        if "颈" in name:
            return "颈部组件"
        return "面部装甲与眼"
    if part == "身体":
        if name.startswith(("背侧", "背甲")):
            return "背侧胸壳"
        if name.startswith("盆骨"):
            return "盆骨壳与内芯"
        if name.startswith(("腰部", "躯干")):
            return "深色腰机构"
        return name
    return part + "外壳与机构"


def export_part(folder, name, origin, objects):
    temporary = bpy.data.collections.new("临时导出")
    bpy.context.scene.collection.children.link(temporary)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    batches = defaultdict(list)
    copied_meshes = []
    mirror_x = Matrix.Diagonal((-1, 1, 1, 1))
    for obj in objects:
        evaluated = obj.evaluated_get(depsgraph)
        mesh = bpy.data.meshes.new_from_object(evaluated, preserve_all_data_layers=True, depsgraph=depsgraph)
        mesh.name = obj.data.name + "_导出"
        offset = obj.matrix_world.copy()
        offset.translation -= origin
        mesh.transform(mirror_x @ offset, shape_keys=False)
        if offset.to_3x3().determinant() > 0:
            mesh.flip_normals()
        mesh.update()
        out_obj = bpy.data.objects.new(obj.name + "_导出", mesh)
        temporary.objects.link(out_obj)
        batches[render_group(name, obj.name)].append(out_obj)
        copied_meshes.append(mesh)

    # 手指、趾甲和轴盖在源文件里独立编辑。刚性部件在运行时合并共用的材质槽。
    copies = []
    for group, batch in batches.items():
        set_selected(batch)
        if len(batch) > 1:
            bpy.ops.object.join()
        combined = bpy.context.object
        # 源工程中同名对象仍存在，保留稳定的中文导出名供重导入匹配。
        combined.name = group + "_网格"
        combined.data.name = combined.name
        copies.append(combined)

    # 使用导出空物体保留单一模型根，全部子网格共享近端参考原点。
    root = bpy.data.objects.new(name + "几何", None)
    temporary.objects.link(root)
    for out_obj in copies:
        out_obj.parent = root
    set_selected([root, *copies])
    result = bpy.ops.export_scene.fbx(
        filepath=str(folder / f"{name}.fbx"), use_selection=True,
        object_types={'MESH', 'EMPTY'}, global_scale=1.0,
        apply_unit_scale=True, apply_scale_options='FBX_SCALE_UNITS',
        axis_forward='-Z', axis_up='Y', bake_space_transform=False,
        mesh_smooth_type='OFF', use_triangles=True, bake_anim=False,
        use_custom_props=False, add_leaf_bones=False,
    )
    if 'FINISHED' not in result:
        raise RuntimeError(f"FBX 导出失败：{name}")
    for out_obj in copies:
        bpy.data.objects.remove(out_obj, do_unlink=True)
    for mesh in copied_meshes:
        bpy.data.meshes.remove(mesh)
    bpy.data.objects.remove(root, do_unlink=True)
    bpy.data.collections.remove(temporary)


def add_bone(bones, name, head, tail, parent):
    bone = bones.new(name)
    bone.head = head
    bone.tail = tail
    if parent:
        bone.parent = bones[parent]
    return bone


def bone_parent(obj, rig, bone):
    world = obj.matrix_world.copy()
    obj.parent = rig
    obj.parent_type = 'BONE'
    obj.parent_bone = bone
    bpy.context.view_layer.update()
    obj.matrix_world = world


def bind_rig(parts, markers, meshes):
    collection = bpy.data.collections.new("装配骨架与定位")
    bpy.context.scene.collection.children.link(collection)
    skeleton = bpy.data.armatures.new("紫白机器人｜自制 A 姿态骨架")
    rig = bpy.data.objects.new("紫白机器人骨架", skeleton)
    collection.objects.link(rig)
    rig.show_in_front = True
    rig.data.display_type = 'STICK'
    finger_bones = {}
    for part, objects in meshes.items():
        for obj in objects:
            bone = obj.get("指骨")
            if bone:
                values = (Vector(obj["指骨原点"]), Vector(obj["指骨末端"]), obj.get("指骨上游", part))
                finger_bones[bone] = values
    set_selected([rig])
    bpy.ops.object.mode_set(mode='EDIT')
    bones = skeleton.edit_bones
    root = add_bone(bones, "地面根", (0, 0, 0), (0, 0, 0.18), None)
    root.use_deform = False
    for name, (head, tail, parent) in parts.items():
        add_bone(bones, name, head, tail, parent or root.name)
    ordered_fingers = set(bones.keys())
    while pending := {name: args for name, args in finger_bones.items() if name not in ordered_fingers}:
        ready = [name for name, args in pending.items() if args[2] in ordered_fingers]
        if not ready:
            raise ValueError(f"手指骨骼上游无法解析：{list(pending)}")
        for name in ready:
            add_bone(bones, name, *pending[name])
        ordered_fingers.update(ready)
    bpy.ops.object.mode_set(mode='OBJECT')
    for part, objects in meshes.items():
        for obj in objects:
            bone_parent(obj, rig, obj.get("指骨", part))
    for name, (bone, position) in markers.items():
        marker = bpy.data.objects.new(name, None)
        marker.empty_display_type = 'CIRCLE'
        marker.empty_display_size = 0.015
        collection.objects.link(marker)
        marker.location = position
        bpy.context.view_layer.update()
        bone_parent(marker, rig, bone)
    return rig


def mesh_extents(meshes):
    points = [obj.matrix_world @ point for objects in meshes.values() for obj in objects
              for point in map(Vector, obj.bound_box)]
    minimum_z = min(point.z for point in points)
    maximum_z = max(point.z for point in points)
    if abs(minimum_z) > 0.001 or abs(maximum_z - 1.650) > 0.001:
        raise ValueError(f"模型边界超出容差：足底 {minimum_z:.6f} m，发盔 {maximum_z:.6f} m")
    return minimum_z, maximum_z


def frame_source():
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type != 'VIEW_3D':
                continue
            space = area.spaces.active
            space.shading.color_type = 'MATERIAL'
            space.overlay.show_floor = False
            space.overlay.show_axis_x = False
            space.overlay.show_axis_y = False
            space.region_3d.view_location = (0, 0, 0.825)
            space.region_3d.view_distance = 2.65
            space.region_3d.view_rotation = Vector((0.22, -1, 0.14)).to_track_quat('Z', 'Y')


def build(target):
    from head_body import build_head_body
    from limbs import build_limbs

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.context.scene.unit_settings.system = 'METRIC'
    bpy.context.scene.unit_settings.length_unit = 'METERS'
    build_head_body()
    build_limbs()
    parts, markers = assembly()
    meshes = regroup(parts)
    add_missing_uvs([obj for objects in meshes.values() for obj in objects])
    bpy.context.view_layer.update()
    print(f"模型尺寸（m）：{mesh_extents(meshes)}；细分对象 {sum(map(len, meshes.values()))} 个。")

    target.mkdir(parents=True, exist_ok=True)
    for name, (origin, _, _) in parts.items():
        export_part(target, name, origin, meshes[name])
    palette = [dict(name=name, color=color, roughness=roughness, metallic=metallic, emission=emission)
               for name, (color, roughness, metallic, emission) in PALETTE.items()]
    (target / "材质与色板.json").write_text(json.dumps(dict(materials=palette), indent=2, ensure_ascii=False), 'utf-8')
    rig = bind_rig(parts, markers, meshes)
    bpy.context.view_layer.update()
    mesh_extents(meshes)
    bpy.ops.object.select_all(action='DESELECT')
    bpy.context.view_layer.objects.active = rig
    frame_source()
    bpy.ops.wm.save_as_mainfile(filepath=str(SOURCE / "紫白机器人.blend"))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    default_target = SOURCE.parents[2] / "FlyGame/Assets/_FlyGame/Art/Models/PurpleAndroid"
    parser.add_argument('--export-dir', type=Path, default=default_target)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    build(args.export_dir.resolve())
