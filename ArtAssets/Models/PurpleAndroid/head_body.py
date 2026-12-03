"""紫白机器人的头部和躯干硬壳，坐标和长度沿用团结工程的米制标定。"""

from math import cos, exp, pi, sin, sqrt

import bmesh
import bpy
from mathutils import Vector

from palette import material


HEAD = "头"
BODY = "身体"


def _world(point):
    x, y, z = point
    return x, -z, y


def _mesh(name, part, vertices, faces, uvs, finish):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([_world(point) for point in vertices], [], faces)
    uv_layer = mesh.uv_layers.new(name="表面展开")
    for polygon, face_uvs in zip(mesh.polygons, uvs):
        polygon.use_smooth = len(polygon.vertices) <= 4
        for loop, uv in zip(polygon.loop_indices, face_uvs):
            uv_layer.data[loop].uv = uv

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()

    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj["部件"] = part
    mesh.materials.append(material(finish))
    return obj


def _interpolate(rows, value):
    """分段单调三次插值，保留表中截面的峰值和极限尺寸。"""
    if value <= rows[0][0]:
        return rows[0][1:]
    if value >= rows[-1][0]:
        return rows[-1][1:]
    i = next(index for index, row in enumerate(rows) if row[0] > value) - 1
    a, b = rows[i:i + 2]
    width = b[0] - a[0]
    t = (value - a[0]) / width
    values = []
    for j in range(1, len(a)):
        slope = (b[j] - a[j]) / width
        left = slope if i == 0 else (a[j] - rows[i - 1][j]) / (a[0] - rows[i - 1][0])
        right = slope if i + 2 == len(rows) else (rows[i + 2][j] - b[j]) / (rows[i + 2][0] - b[0])
        tangent_a = 2 * slope * left / (slope + left) if slope * left > 0 else 0
        tangent_b = 2 * slope * right / (slope + right) if slope * right > 0 else 0
        values.append(
            (2*t**3 - 3*t**2 + 1) * a[j]
            + (t**3 - 2*t**2 + t) * width * tangent_a
            + (-2*t**3 + 3*t**2) * b[j]
            + (t**3 - t**2) * width * tangent_b
        )
    return values


def _cross_section(y, theta, rows, front_detail=None):
    width, front, back = _interpolate(rows, y)
    x = width * sin(theta)
    z = (front + back + (front - back) * cos(theta)) * 0.5
    if front_detail and cos(theta) > 0:
        z += front_detail(x, y) * cos(theta)
    return x, y, z


def _loft(name, part, rows, finish, front_detail=None, segments=40, levels=24):
    """带后部 UV 接缝的封闭截面网格。"""
    y0, y1 = rows[0][0], rows[-1][0]
    vertices = [
        _cross_section(y0 + (y1 - y0) * v / levels, pi + 2*pi * u / segments, rows, front_detail)
        for v in range(levels + 1)
        for u in range(segments)
    ]
    faces, uvs = [], []
    for v in range(levels):
        for u in range(segments):
            i, j = v * segments + u, v * segments + (u + 1) % segments
            faces.append((i, j, j + segments, i + segments))
            uvs.append((
                (.02 + .96 * u / segments, .02 + .72 * v / levels),
                (.02 + .96 * (u + 1) / segments, .02 + .72 * v / levels),
                (.02 + .96 * (u + 1) / segments, .02 + .72 * (v + 1) / levels),
                (.02 + .96 * u / segments, .02 + .72 * (v + 1) / levels),
            ))
    for level, center in ((0, .22), (levels, .78)):
        end = [level * segments + u for u in range(segments)]
        if level == 0:
            end.reverse()
        faces.append(end)
        uvs.append([(center + .09 * sin(2*pi*i / segments), .87 + .09 * cos(2*pi*i / segments)) for i in end])
    return _mesh(name, part, vertices, faces, uvs, finish)


def _panel(name, part, surface, inset, finish, cols=28, rows=18):
    """以可单独编辑的外表面、内表面和封边表示硬壳。"""
    base = [(u / cols, v / rows) for v in range(rows + 1) for u in range(cols + 1)]
    exterior = [surface(u, v) for u, v in base]
    vertices = exterior + [inset(point, u, v) for point, (u, v) in zip(exterior, base)]
    offset = len(base)
    faces, uvs = [], []
    for v in range(rows):
        for u in range(cols):
            i = v * (cols + 1) + u
            ring = (i, i + 1, i + cols + 2, i + cols + 1)
            for layer, face in ((0, ring), (1, [j + offset for j in reversed(ring)])):
                faces.append(face)
                uvs.append([
                    (.02 + .47 * layer + .45 * base[j % offset][0], .02 + .90 * base[j % offset][1])
                    for j in face
                ])
    edge = [u for u in range(cols + 1)]
    edge.extend(v * (cols + 1) + cols for v in range(1, rows + 1))
    edge.extend(rows * (cols + 1) + u for u in reversed(range(cols)))
    edge.extend(v * (cols + 1) for v in reversed(range(1, rows)))
    for k, i in enumerate(edge):
        j = edge[(k + 1) % len(edge)]
        faces.append((j, i, i + offset, j + offset))
        uvs.append(((k / len(edge), .94), ((k + 1) / len(edge), .94),
                    ((k + 1) / len(edge), .98), (k / len(edge), .98)))
    return _mesh(name, part, vertices, faces, uvs, finish)


def _tube(name, part, points, radius, finish, segments=8):
    """沿薄接缝、眉线和装甲指示槽生成圆截面。"""
    vertices, faces, uvs = [], [], []
    for i, point in enumerate(points):
        xyz = Vector(point)
        tangent = Vector(points[min(i + 1, len(points) - 1)]) - Vector(points[max(0, i - 1)])
        tangent.normalize()
        guide = Vector((0, 0, 1)) if abs(tangent.z) < .95 else Vector((1, 0, 0))
        normal = tangent.cross(guide).normalized()
        binormal = tangent.cross(normal)
        taper = .52 + .48 * min(i, len(points) - 1 - i, 3) / 3
        for j in range(segments):
            t = 2*pi*j / segments
            vertices.append(xyz + radius * taper * (normal * cos(t) + binormal * sin(t)))
    for i in range(len(points) - 1):
        for j in range(segments):
            a, b = i * segments + j, i * segments + (j + 1) % segments
            faces.append((a, b, b + segments, a + segments))
            uvs.append(((i / len(points), j / segments), (i / len(points), (j + 1) / segments),
                        ((i + 1) / len(points), (j + 1) / segments), ((i + 1) / len(points), j / segments)))
    for end in (0, len(vertices) - segments):
        faces.append(tuple(end + j for j in range(segments)))
        uvs.append([(.5 + .4*cos(2*pi*j / segments), .5 + .4*sin(2*pi*j / segments)) for j in range(segments)])
    return _mesh(name, part, vertices, faces, uvs, finish)


def _front_inset(depth):
    return lambda point, _u, _v: (point[0], point[1], point[2] - depth)


_FACE = [
    (1.414, .010, .066, .035),
    (1.423, .034, .094, .018),
    (1.439, .061, .104, -.012),
    (1.459, .077, .109, -.035),
    (1.480, .086, .111, -.047),
    (1.499, .090, .111, -.050),
    (1.521, .092, .113, -.052),
    (1.547, .090, .108, -.049),
    (1.568, .077, .095, -.039),
    (1.586, .054, .079, -.021),
    (1.595, .014, .051, .012),
]


def _face_features(x, y):
    nose = .0091 * exp(-((x / .010)**2 + ((y - 1.467) / .011)**2))
    bridge = .0029 * exp(-((x / .008)**2 + ((y - 1.486) / .026)**2))
    cheek = .0020 * exp(-(((abs(x) - .052) / .029)**2 + ((y - 1.464) / .014)**2))
    eye_socket = .0024 * exp(-(((abs(x) - .048) / .027)**2 + ((y - 1.495) / .014)**2))
    return nose + bridge + cheek - eye_socket


def _face_depth(x, y):
    width, front, back = _interpolate(_FACE, y)
    scale = sqrt(max(0.0, 1 - (x / width)**2))
    return (front + back + (front - back) * scale) * .5 + _face_features(x, y) * scale


def _face_shape(name, finish, center_x, center_y, rx, top, bottom, depth, eye=False, tilt=0):
    vertices, faces, uvs = [], [], []
    segments = 36
    edges = []
    for j in range(segments):
        t = 2*pi*j / segments
        dx = cos(t)
        y = abs(sin(t))**1.2 if eye else abs(sin(t))
        edges.append((rx * dx, (top if t < pi else -bottom) * y + tilt * dx))
    for i, scale in enumerate((.20, .52, .79, 1.0, 1.0)):
        for dx, dy in edges:
            x, y = center_x + dx * scale, center_y + dy * scale
            bulge = .0007 * (1 - scale**2)
            vertices.append((x, y, _face_depth(x, y) + depth + bulge - (.0016 if i == 4 else 0)))
    faces.append(tuple(range(segments)))
    uvs.append([(.5 + .10*cos(2*pi*j / segments), .5 + .10*sin(2*pi*j / segments)) for j in range(segments)])
    for i in range(4):
        for j in range(segments):
            a, b = i * segments + j, i * segments + (j + 1) % segments
            face = (a, b, b + segments, a + segments)
            faces.append(face)
            uvs.append([(.5 + min(.49, (k//segments + 1) * .115) * cos(2*pi*k / segments),
                         .5 + min(.49, (k//segments + 1) * .115) * sin(2*pi*k / segments)) for k in face])
    faces.append(tuple(4 * segments + j for j in range(segments)))
    uvs.append([(.5 + .48*cos(2*pi*j / segments), .5 + .48*sin(2*pi*j / segments)) for j in range(segments)])
    _mesh(name, HEAD, vertices, faces, uvs, finish)


def _face():
    _loft("面部装甲", HEAD, _FACE, "面部装甲", _face_features, 64, 58)
    for sign, side in ((-1, "左"), (1, "右")):
        x = .0478 * sign
        _face_shape(f"{side}眼轮廓", "深色瞳线", x, 1.493, .0280, .0165, .0131, .0011, True, .0041 * sign)
        _face_shape(f"{side}眼白", "眼白", x, 1.4915, .0251, .0130, .0112, .0024, True, .0038 * sign)
        _face_shape(f"{side}虹膜外缘", "深紫接缝", x, 1.493, .0137, .0124, .0118, .0034)
        _face_shape(f"{side}虹膜", "紫色虹膜", x, 1.4931, .0119, .0113, .0109, .0042)
        _face_shape(f"{side}瞳孔", "深色瞳线", x, 1.4935, .0057, .0086, .0080, .0050)
        _face_shape(f"{side}眼主反光", "眼部高光", x - .0040, 1.4975, .00335, .00325, .00325, .0059)
        _face_shape(f"{side}眼次反光", "浅紫饰条", x + .0049, 1.4881, .0016, .0017, .0017, .0056)
        line = []
        for k in range(17):
            u = k / 16
            a = sign * (.032 + .039 * u)
            b = 1.517 + .0053 * sin(pi*u) - .0016 * u
            line.append((a, b, _face_depth(a, b) + .00045))
        _tube(f"{side}眉线", HEAD, line, .0010, "深紫接缝")
    line = []
    for k in range(21):
        x = -.013 + .026 * k / 20
        y = 1.4482 + .0013 * cos(pi*x / .013)
        line.append((x, y, _face_depth(x, y) + .00045))
    _tube("闭合唇缝", HEAD, line, .00063, "深紫接缝")


def _dome(theta, u):
    bottom = 1.424 + .117 * (.5 + .5 * cos(theta))**.90
    radius = sin(u * pi * .768)
    return (
        .1178 * radius * sin(theta),
        1.650 - (1.650 - bottom) * (1 - cos(u * pi / 2)),
        .0175 + .115 * radius * cos(theta),
    )


_CREST = [
    (1.510, .002, .112),
    (1.520, .016, .120),
    (1.534, .030, .130),
    (1.556, .046, .137),
    (1.584, .060, .140),
    (1.607, .064, .136),
    (1.626, .057, .119),
    (1.640, .039, .091),
    (1.646, .019, .064),
]


def _crest_depth(x, y):
    width, front = _interpolate(_CREST, y)
    return front - .015 * min(1.0, (x / width)**2)


def _helmet():
    for sign, side in ((-1, "左"), (1, "右")):
        def cap(u, v):
            theta = sign * (.0038 + (pi - .0076) * u)
            return _dome(theta, .0010 + .9990 * v)

        def cap_inner(point, _u, _v):
            x, y, z = point
            return .965 * x, y - .0025, .0175 + .966 * (z - .0175)

        _panel(f"发盔·{side}后壳", HEAD, cap, cap_inner, "紫色发盔", 42, 32)

        def side_plate(u, v):
            across = 2*u - 1
            x = sign * (.091 + .022 * sin(pi*v) + .007 * (.5 - u) * sin(pi*v))
            y = 1.390 + .205 * v + .009 * abs(across) * (1 - v)
            width = .001 + .038 * sin(pi * v**.77)**.75
            z = .042 + .021 * (1 - v) + across * width
            return x - sign * .006 * abs(across)**2 * sin(pi*v), y, z

        def side_inner(point, _u, v):
            thickness = .001 + .010 * min(1.0, v * 5)
            return point[0] - sign * thickness, point[1], point[2] - .002 * v

        _panel(f"发盔·{side}垂片", HEAD, side_plate, side_inner, "紫色发盔", 20, 28)

        def fringe(u, v):
            across = 2*u - 1
            x = sign * (.046 + .026 * sin(pi*v*.90) + (.010 + .014*sin(pi*v))*across)
            y = 1.526 + .098 * v + .014 * across**2 * (1-v) + .003 * across
            z = .113 + .022 * sin(pi*v*.90) - .023 * v**3 - .019*across**2
            return x, y, z

        _panel(f"发盔·{side}额甲", HEAD, fringe, _front_inset(.014), "紫色发盔", 20, 26)

        def clasp(u, v):
            p, q = 2*u - 1, 2*v - 1
            y = 1.572 + .013*q - .005*p
            z = .063 + .014*p + .003*q
            x = sign * (.1125 + .004*sin(pi*u)*sin(pi*v) - .003*p - .002*q)
            return x, y, z

        _panel(f"发盔·{side}白色卡扣", HEAD, clasp, side_inner, "冷白硬壳", 14, 10)

    _loft("发盔内衬", HEAD, [
        (1.424, .037, .066, -.041), (1.444, .070, .082, -.058),
        (1.496, .086, .098, -.084), (1.558, .101, .108, -.091),
        (1.607, .077, .093, -.062), (1.636, .036, .049, -.016),
        (1.645, .012, .025, .011),
    ], "深紫接缝")

    def crown(u, v):
        y = 1.510 + (1.646 - 1.510) * v
        width, _front = _interpolate(_CREST, y)
        x = (2*u - 1) * width
        return x, y, _crest_depth(x, y)

    _panel("发盔·中央额甲", HEAD, crown, _front_inset(.012), "紫色发盔")

    def on_crest(name, width, height, y_center, bow, lift, finish):
        def surface(u, v):
            a, b = 2*u - 1, 2*v - 1
            x = width * a * (1 - .027 * abs(b)**6)
            y = y_center + height * b - bow * a*a
            return x, y, _crest_depth(x, y) + lift * (1 - .28 * abs(a)**10 - .2 * abs(b)**10)
        _panel(name, HEAD, surface, _front_inset(lift + .002), finish, 24, 10)

    on_crest("额带底座", .056, .0098, 1.617, .009, .0021, "深紫接缝")
    on_crest("冷白额带", .0545, .0071, 1.617, .009, .0037, "冷白硬壳")
    on_crest("额灯黑色边框", .0257, .0076, 1.593, .0018, .0031, "深色瞳线")
    on_crest("青蓝额灯透镜", .0219, .0046, 1.593, .0018, .0052, "青蓝额灯")

    # 顶部两个毛坯壳面共用这一内藏帽扣基准，最高点精确为 1650 mm。
    _loft("发盔顶冠", HEAD, [
        (1.6454, .0032, .0212, .0138), (1.6488, .0018, .0193, .0157),
        (1.6500, .00038, .01788, .01712),
    ], "紫色发盔", segments=20, levels=8)


def _armor_patch(name, part, profile, direction, finish, shaping=None):
    def surface(u, v):
        angle = (2*u - 1) * pi * .5
        y0, y1 = profile[0][0], profile[-1][0]
        y = y0 + (y1 - y0) * v
        half_width, edge, crown = _interpolate(profile, y)
        x = sin(angle) * half_width
        z = edge + (crown - edge) * cos(angle)**.70
        if shaping:
            dy, dz = shaping(u, v, x, y)
            y += dy
            z += dz
        return x, y, z

    def inner(point, _u, _v):
        x, y, z = point
        return .967*x, y, z - direction * .006
    _panel(name, part, surface, inner, finish, 36, 30)
    return surface


def _body():
    core_profile = [
        (1.038, .046, .096, -.002), (1.109, .065, .103, -.029),
        (1.169, .075, .110, -.037), (1.231, .088, .112, -.039),
        (1.299, .086, .071, -.043), (1.353, .061, .056, -.023),
        (1.386, .027, .050, -.008),
    ]
    _loft("躯干承力内芯", BODY, core_profile, "深炭关节")

    def front_shape(u, v, x, y):
        lobe = exp(-(((abs(x) - .052) / .034)**2 + ((y - 1.245) / .055)**2))
        split = exp(-((x / .021)**2 + ((y - 1.222) / .042)**2))
        hem = .020 * (1-v)**4 * (exp(-(x/.030)**2) + 1.1*abs(2*u-1)**5)
        return hem, .0170*lobe - .0110*split

    chest = _armor_patch("胸前冷白壳", BODY, [
        (1.205, .080, -.010, .109), (1.229, .103, -.008, .139),
        (1.263, .110, -.008, .132), (1.299, .103, -.006, .101),
        (1.332, .089, -.004, .080), (1.366, .076, .004, .071),
        (1.390, .035, .016, .062),
    ], 1, "冷白硬壳", front_shape)

    def collar_tag(u, v):
        x, y, z = chest(.5 + .052 * (2*u - 1), .924 + .023 * (2*v - 1))
        return x, y, z + .0019 * (1 - .42 * abs(2*u-1)**10 - .34 * abs(2*v-1)**10)

    _panel("领口识别扣", BODY, collar_tag, _front_inset(.0032), "石墨饰件", 10, 8)

    def back_shape(u, v, x, _y):
        notch = .020 * exp(-(x / .046)**2) * (1-v)**4
        rim = .010 * abs(2*u-1)**5 * (1-v)**5
        spine = -.0030 * exp(-(x / .021)**2) * sin(pi*v)**2
        return notch + rim, spine

    rear = _armor_patch("背侧冷白胸壳", BODY, [
        (1.186, .075, .000, -.044), (1.221, .097, -.002, -.051),
        (1.254, .110, -.003, -.052), (1.302, .104, -.008, -.058),
        (1.341, .088, -.003, -.044), (1.369, .069, .006, -.025),
        (1.390, .035, .016, -.015),
    ], -1, "冷白硬壳", back_shape)

    for sign, label in ((-1, "左"), (1, "右")):
        points = []
        for step in range(21):
            t = step / 20
            x, y, z = rear(.5 + sign * (.17 + .08 * t), .24 + .54 * t)
            points.append((x, y, z - .0010))
        _tube(f"背甲{label}段压线", BODY, points, .00080, "淡紫内壳")

    _loft("颈座外圈", BODY, [
        (1.368, .040, .060, -.018), (1.383, .038, .064, -.018),
        (1.401, .036, .057, -.014), (1.405, .030, .050, -.006),
    ], "冷白硬壳", levels=12)
    _loft("颈部转轴", HEAD, [
        (1.393, .024, .049, .000), (1.401208, .027, .051436, -.002564),
        (1.411, .025, .050, -.001), (1.429, .029, .054, -.005),
    ], "深炭关节", levels=16)
    _loft("白色颈护套", HEAD, [
        (1.408, .026, .052, -.003), (1.416, .026, .053, -.004),
        (1.431, .027, .059, -.007), (1.448, .033, .062, -.010),
    ], "面部装甲", levels=16)

    for y in (1.157, 1.180):
        band = []
        for offset, relief in ((-.0053, -.001), (-.0031, .0028), (.0031, .0028), (.0053, -.001)):
            height = y + offset
            width, front, back = _interpolate(core_profile, height)
            band.append((height, width + relief, front + relief, back - relief))
        _loft(f"腰部承力环·{round(y*1000)}", BODY, band, "石墨饰件", segments=40, levels=10)

    _loft("收腰腹壳", BODY, [
        (1.058, .065, .101, -.019), (1.066, .075, .108, -.026),
        (1.084, .074, .113, -.030), (1.113, .070, .116, -.030),
        (1.137, .068, .110, -.029), (1.144, .065, .101, -.023),
    ], "冷白硬壳")

    _loft("盆骨承力内芯", BODY, [
        (.875, .012, .050, .031), (.907, .042, .087, -.005),
        (.949, .073, .123, -.035), (.989, .098, .121, -.039),
        (1.022, .082, .107, -.038), (1.061, .058, .090, -.019),
    ], "深炭关节")

    def pelvis_shape(u, v, _x, _y):
        return .071 * abs(2*u-1)**1.6 * (1-v)**3, 0

    pelvis = [
        (.871, .033, .039, .081), (.888, .049, .043, .098),
        (.915, .080, .047, .121), (.949, .107, .045, .131),
        (.980, .118, .043, .131), (1.015, .100, .036, .124),
        (1.046, .078, .027, .111), (1.059, .064, .024, .099),
    ]
    front = _armor_patch("盆骨前置装甲", BODY, pelvis, 1, "冷白硬壳", pelvis_shape)
    _armor_patch("盆骨平整后壳", BODY, [
        (y, w, edge, edge - (z - edge)) for y, w, edge, z in pelvis
    ], -1, "冷白硬壳", pelvis_shape)

    for sign, label in ((-1, "左"), (1, "右")):
        curve = []
        for step in range(27):
            t = step / 26
            x, y, z = front(.5 + sign * (.14 + .15*sin(t*pi/2)), .18 + .72*t)
            curve.append((x, y, z + .00085))
        _tube(f"盆骨前壳{label}接缝", BODY, curve, .00078, "淡紫内壳")
    line = []
    for k in range(13):
        x, y, z = front(.5, .65 + k / 80)
        line.append((x, y, z + .0003))
    _tube("盆骨前壳定位槽", BODY, line, .00165, "淡紫内壳")


def build_head_body():
    _face()
    _helmet()
    _body()
