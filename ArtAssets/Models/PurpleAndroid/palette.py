import bpy


# sRGB、粗糙度、金属度、自发光强度。色板与团结材质使用同一数据。
PALETTE = {
    "冷白硬壳": ("#E5E5EE", 0.46, 0.12, 0.0),
    "淡紫内壳": ("#BDB7CF", 0.46, 0.16, 0.0),
    "深炭关节": ("#30303A", 0.48, 0.34, 0.0),
    "石墨饰件": ("#4B495A", 0.34, 0.50, 0.0),
    "钛灰五金": ("#817F95", 0.29, 0.65, 0.0),
    "紫色发盔": ("#7250BE", 0.44, 0.16, 0.0),
    "深紫接缝": ("#382854", 0.45, 0.19, 0.0),
    "浅紫饰条": ("#A386E2", 0.42, 0.22, 0.0),
    "青蓝额灯": ("#58E5F4", 0.27, 0.14, 1.6),
    "面部装甲": ("#F1ECF5", 0.49, 0.00, 0.0),
    "眼白": ("#F1EDF9", 0.26, 0.00, 0.0),
    "紫色虹膜": ("#7457B9", 0.28, 0.08, 0.0),
    "深色瞳线": ("#21192E", 0.42, 0.00, 0.0),
    "眼部高光": ("#FCF8FF", 0.25, 0.00, 0.1),
}


def to_linear(channel):
    return channel / 12.92 if channel <= 0.04045 else ((channel + 0.055) / 1.055) ** 2.4


def material(name):
    existing = bpy.data.materials.get(name)
    if existing is not None:
        return existing
    hex_color, roughness, metallic, emission = PALETTE[name]
    rgb = tuple(to_linear(int(hex_color[index:index + 2], 16) / 255.0) for index in (1, 3, 5))
    rgba = (*rgb, 1.0)
    created = bpy.data.materials.new(name)
    created.use_nodes = True
    created.diffuse_color = rgba
    created.roughness = roughness
    created.metallic = metallic
    shader = next(node for node in created.node_tree.nodes if node.type == 'BSDF_PRINCIPLED')
    shader.inputs['Base Color'].default_value = rgba
    shader.inputs['Roughness'].default_value = roughness
    shader.inputs['Metallic'].default_value = metallic
    shader.inputs['Emission Color'].default_value = rgba
    shader.inputs['Emission Strength'].default_value = emission
    return created
