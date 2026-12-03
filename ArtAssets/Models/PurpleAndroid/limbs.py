"""以团结标定米坐标造型，再转换到 Blender 源工程。"""

from math import cos, pi, sin

import bmesh
import bpy
from mathutils import Vector

from palette import material


RIGHT = Vector((1, 0, 0))
UP = Vector((0, 1, 0))
FRONT = Vector((0, 0, 1))


def _blender(point):
    return Vector((point.x, -point.z, point.y))


def _interpolate(rows, at):
    """分段单调三次曲线，保留指定截面的实际尺寸。"""
    index = next((i for i in range(len(rows) - 1) if at <= rows[i + 1][0]), len(rows) - 2)
    a, b = rows[index:index + 2]
    width = b[0] - a[0]
    t = (at - a[0]) / width

    def gradient(left, right):
        return 2 * left * right / (left + right) if left * right > 0 else 0

    output = []
    for column in range(1, len(a)):
        slope = (b[column] - a[column]) / width
        left_slope = slope
        right_slope = slope
        if index > 0:
            before = rows[index - 1]
            left_slope = gradient((a[column] - before[column]) / (a[0] - before[0]), slope)
        if index + 2 < len(rows):
            after = rows[index + 2]
            right_slope = gradient(slope, (after[column] - b[column]) / (after[0] - b[0]))
        output.append(
            (2*t**3 - 3*t*t + 1)*a[column] + (-2*t**3 + 3*t*t)*b[column]
            + (t**3 - 2*t*t + t)*width*left_slope + (t**3 - t*t)*width*right_slope
        )
    return output


def _samples(rows, subdivisions):
    values = [a[0] + (b[0] - a[0]) * step / subdivisions
              for a, b in zip(rows, rows[1:]) for step in range(subdivisions)]
    return [*values, rows[-1][0]]


def _mesh(part, name, finish, vertices, faces, uv_faces, flat=()):
    origin = sum(vertices, Vector()) / len(vertices)
    data = bpy.data.meshes.new(name)
    data.from_pydata([_blender(p - origin) for p in vertices], [], faces)
    data.update()
    uv_map = data.uv_layers.new(name="表面 UV")
    for polygon, uvs in zip(data.polygons, uv_faces):
        polygon.use_smooth = polygon.index not in flat
        for loop, uv in zip(polygon.loop_indices, uvs):
            uv_map.data[loop].uv = uv
    if flat:
        mesh = bmesh.new()
        mesh.from_mesh(data)
        bmesh.ops.recalc_face_normals(mesh, faces=list(mesh.faces))
        mesh.to_mesh(data)
        mesh.free()
    obj = bpy.data.objects.new(name, data)
    bpy.context.collection.objects.link(obj)
    obj.location = _blender(origin)
    obj.data.materials.append(material(finish))
    obj['部件'] = part
    return obj


def _skin(part, name, finish, rows, segments=32):
    vertices = [point for row in rows for point in row]
    faces = []
    uvs = []
    last_row = len(rows) - 1
    for r in range(last_row):
        v0, v1 = .25 + .73*r/last_row, .25 + .73*(r + 1)/last_row
        for n in range(segments):
            j = (n + 1) % segments
            i0, i1 = r * segments, (r + 1) * segments
            faces.append((i0+n, i0+j, i1+j, i1+n))
            u0, u1 = n / segments, (n + 1) / segments
            uvs.append(((u0, v0), (u1, v0), (u1, v1), (u0, v1)))
    for row, uv_center in ((0, .18), (last_row, .43)):
        faces.append(tuple(row * segments + n for n in range(segments)))
        uvs.append(tuple((uv_center + .095 * cos(2*pi*n/segments),
                          .12 + .095 * sin(2*pi*n/segments)) for n in range(segments)))
    return _mesh(part, name, finish, vertices, faces, uvs, (len(faces) - 2, len(faces) - 1))


class Frame:
    def __init__(self, start, end, side):
        self.start = start
        self.axis = (end - start).normalized()
        self.outer = side * (RIGHT - self.axis * RIGHT.dot(self.axis)).normalized()
        self.front = (FRONT - self.axis * FRONT.dot(self.axis)
                      - self.outer * FRONT.dot(self.outer)).normalized()

    def at(self, distance):
        return self.start + (.001 * distance) * self.axis

    def surface(self, rows, distance, angle, raised=0):
        inside, outside, front, back, offset, cut = _interpolate(rows, distance)
        across, depth = cos(angle), sin(angle)
        radius = outside if across >= 0 else inside
        depth_radius = front if depth >= 0 else back
        centre = self.at(distance + cut * depth)
        return (centre + self.outer * (.001 * (radius + raised) * across)
                + self.front * (.001 * ((depth_radius + raised) * depth + offset)))


def _shell(part, name, frame, profile, finish='冷白硬壳', segments=36, subdivisions=3):
    rings = [[frame.surface(profile, distance, 2*pi*n/segments) for n in range(segments)]
             for distance in _samples(profile, subdivisions)]
    return _skin(part, part + name, finish, rings, segments)


def _stripe(part, name, frame, profile, angles, distance, width, finish, count=24, raised=.14):
    """在弧形外壳上做可修改的饰缝或嵌件色块。"""
    vertices = []
    for index in range(count + 1):
        along = index / count
        angle = angles[0] + (angles[1] - angles[0]) * along
        centre = distance[0] + (distance[1] - distance[0]) * along
        half_width = width * .5 * max(.12, min(1, 8*along, 8*(1-along)))
        for offset in (-half_width, half_width):
            vertices.append(frame.surface(profile, centre + offset, angle, raised))
    faces = [(2*i, 2*i+1, 2*i+3, 2*i+2) for i in range(count)]
    uvs = [((i/count, 0), (i/count, 1), ((i+1)/count, 1), ((i+1)/count, 0))
           for i in range(count)]
    # 左右使用独立网格，朝外一面先按几何核对，开口色块不能靠闭合体猜法线。
    across = vertices[1] - vertices[0]
    near = vertices[2] - vertices[0]
    radial = (vertices[0] - frame.at(distance[0])).project(frame.outer)
    radial += (vertices[0] - frame.at(distance[0])).project(frame.front)
    if across.cross(near).dot(radial) < 0:
        faces = [tuple(reversed(face)) for face in faces]
        uvs = [tuple(reversed(uv)) for uv in uvs]
    return _mesh(part, part + name, finish, vertices, faces, uvs)


def _drum(part, name, center, axis, cross, profile, finish='深炭关节', segments=32, ellipse=1):
    """轴向圆鼓与分体机械端盖。"""
    normal = axis.cross(cross).normalized()
    rings = []
    for length, radius in profile:
        rings.append([center + .001 * (axis*length + cross*(radius*cos(2*pi*n/segments))
                                       + normal*(ellipse*radius*sin(2*pi*n/segments)))
                      for n in range(segments)])
    return _skin(part, part + name, finish, rings, segments)


def _joint(part, label, centre, frame, width, height, depth, accent='石墨饰件'):
    _drum(part, label + '活动鼓', centre, frame.outer, frame.axis,
          [(-width, height*.42), (-.93*width, height*.69), (-.76*width, height*.86),
           (-.49*width, height*.96), (0, height), (.49*width, height*.96),
           (.76*width, height*.86), (.93*width, height*.70), (width, height*.43)],
          ellipse=depth/height)
    _drum(part, label + '外端盖', centre, frame.outer, frame.axis,
          [(width-4, height*.64), (width-2, height*.65), (width+.2, height*.61),
           (width+1.2, height*.52), (width+1.8, height*.39)], accent)
    _drum(part, label + '前轴承', centre, frame.front, frame.axis,
          [(depth-6, height*.60), (depth-3, height*.62), (depth+.2, height*.57),
           (depth+1.4, height*.47), (depth+2.2, height*.35)], accent)


def _upper_arm(part, shoulder, elbow, side):
    frame = Frame(shoulder, elbow, side)
    profile = [
        (37, 28, 28, 26, 25, 0, -5), (41, 33, 34, 31, 31, 0, -5),
        (52, 36, 40, 37, 38, 0, -5), (77, 37, 42, 38, 38, 0, -4),
        (103, 36, 41, 37, 36, 1, -3), (137, 32, 37, 33, 34, 1, -2),
        (173, 29, 33, 31, 32, 0, 0), (192, 26, 30, 27, 28, 0, 2),
        (200, 23, 26, 24, 24, 0, 3), (203, 19, 22, 21, 21, 0, 3),
    ]
    _joint(part, '肩', shoulder, frame, 40, 43, 41)
    _shell(part, '陶瓷外壳', frame, profile)
    _stripe(part, '肩侧检修口', frame, profile, (-.24, .57), (63, 68), 6, '石墨饰件')
    _stripe(part, '后侧接缝', frame, profile, (3.8, 4.15), (76, 169), 1.15, '淡紫内壳')


def _forearm(part, elbow, wrist, side):
    frame = Frame(elbow, wrist, side)
    profile = [
        (27, 25, 25, 24, 23, 0, -2), (31, 30, 30, 29, 28, 0, -2),
        (43, 34, 35, 32, 31, 1, -2), (66, 37, 39, 34, 36, 2, -1),
        (94, 34, 37, 32, 35, 2, 0), (127, 30, 32, 28, 31, 1, 0),
        (155, 25, 28, 24, 26, 0, 0), (181, 21, 23, 21, 22, 0, 0),
        (191, 20, 22, 19, 20, 0, 0), (193.65, 18, 20, 17, 18, 0, 0),
    ]
    _joint(part, '肘', elbow, frame, 33, 35, 34)
    _shell(part, '陶瓷外壳', frame, profile)
    _stripe(part, '腕端分件线', frame, profile, (-.02, 2*pi-.023), (177, 177), 1.1, '淡紫内壳', count=60)
    _stripe(part, '后盖接缝', frame, profile, (4.22, 4.50), (52, 154), .95, '淡紫内壳')


def _finger_piece(part, digit, index, start, end, side, radii, tip):
    frame = Frame(start, end, side)
    length = (end - start).length * 1000
    outer, depth = radii
    end_radius = .22 if tip else .70
    profile = [
        (.7, .72*outer, .72*outer, .75*depth, .75*depth, 0, 0),
        (.17*length, outer, outer, depth, depth, 0, 0),
        (.57*length, .94*outer, .97*outer, .94*depth, .94*depth, 0, 0),
        (.86*length, .72*outer, .75*outer, .76*depth, .74*depth, 0, 0),
        (length if tip else length-.65, end_radius*outer, end_radius*outer,
         end_radius*depth, end_radius*depth, 0, 0),
    ]
    name = digit + str(index)
    objects = [_shell(part, name + '指壳', frame, profile, segments=16, subdivisions=2)]
    if index > 1:
        objects.append(_drum(part, name + '指铰', start, frame.axis, frame.outer,
                             [(-1.5, .64*outer), (-.45, .73*outer), (.7, .72*outer), (1.7, .61*outer)],
                             segments=14, ellipse=.84*depth/outer))
    for obj in objects:
        obj['指骨'] = part + name
        obj['指骨上游'] = part if index == 1 else part + digit + str(index - 1)
        obj['指骨原点'] = tuple(_blender(start))
        obj['指骨末端'] = tuple(_blender(end))


def _hand(part, wrist, tip, side):
    frame = Frame(wrist, tip, side)
    profile = [
        (4.5, 14, 14, 10.5, 10.5, 0, 0), (8, 18, 18, 14, 14, 0, 0),
        (19, 23, 22, 16, 16, 0, 1), (31, 32, 27, 17, 17, 0, 0),
        (46, 37, 35, 17, 16, 0, 1), (60, 34, 37, 16, 16, 0, 0),
        (71, 30, 35, 14, 13, 0, -1), (77, 22, 26, 11, 10, 0, -1),
        (80, 11, 13, 7, 6, 0, -1),
    ]
    _drum(part, '腕筒', wrist, frame.axis, frame.outer,
          [(-13, 17), (-10, 19), (-6, 21), (1, 21), (8, 19.5), (14, 16)], ellipse=.86)
    _shell(part, '掌甲', frame, profile, segments=32)
    _stripe(part, '手背盖缝', frame, profile, (3.66, 5.72), (41, 43), 1.15, '淡紫内壳', raised=.34)

    def point(distance, lateral, depth):
        return frame.at(distance) + .001*(lateral*frame.outer + depth*frame.front)

    fingers = (
        ('拇指', ((39, -23, 2), (56, -43, 7), (74, -52, 11), (87, -55, 14)), (9.4, 8.5)),
        ('食指', ((70, -19, 0), (99, -23, -4), (128, -25, -2), (147, -26, 1)), (8.0, 7.8)),
        ('中指', ((74, 0, 0), (105, 0, -2), (134, 0, -2), (156.986, 0, 0)), (8.3, 8.1)),
        ('无名指', ((73, 17, 0), (101, 18, -3), (128, 19, -1), (149, 19, 2)), (7.6, 7.4)),
        ('小指', ((66, 30, 0), (90, 36, -3), (112, 39, 0), (131, 40, 4)), (6.8, 7.0)),
    )
    for digit, coordinates, radii in fingers:
        pivots = [point(*value) for value in coordinates]
        for i, (start, end) in enumerate(zip(pivots, pivots[1:]), start=1):
            taper = (1.0, .91, .82)[i - 1]
            _finger_piece(part, digit, i, start, end, side, tuple(taper*r for r in radii), i == 3)


def _thigh(part, hip, knee, side):
    frame = Frame(hip, knee, side)
    profile = [
        (34, 36, 44, 48, 43, -1, -11), (39, 47, 54, 52, 49, -1, -10),
        (51, 57, 63, 59, 58, -3, -9), (69, 62, 69, 67, 64, -4, -7),
        (95, 64, 75, 72, 69, -6, -6), (136, 66, 79, 73, 76, -7, -4),
        (181, 63, 78, 73, 77, -7, -3), (239, 56, 69, 67, 72, -5, 0),
        (294, 50, 59, 61, 64, -3, 3), (338, 44, 51, 54, 55, 1, 6),
        (370, 39, 43, 46, 46, 3, 11), (386, 31, 36, 38, 34, 3, 12),
        (391, 24, 28, 30, 26, 2, 12),
    ]
    _joint(part, '髋', hip, frame, 52, 56, 59)
    _shell(part, '陶瓷外壳', frame, profile, segments=44)
    _stripe(part, '髋下导向槽', frame, profile, (-1.1, 1.65), (62, 75), 9, '石墨饰件', count=36, raised=.28)
    _stripe(part, '导向槽边缘', frame, profile, (-1.1, 1.65), (56, 69), 1.3, '淡紫内壳', count=36)
    _stripe(part, '后壳接缝', frame, profile, (4.13, 4.35), (99, 340), 1.2, '淡紫内壳', count=40, raised=.19)


def _shin(part, knee, ankle, side):
    frame = Frame(knee, ankle, side)
    profile = [
        (31, 33, 32, 30, 39, 1, -8), (35, 40, 39, 37, 43, 1, -8),
        (46, 45, 46, 46, 50, 1, -7), (65, 49, 55, 49, 60, 0, -6),
        (91, 47, 64, 51, 66, -2, -5), (128, 46, 66, 49, 69, -3, -3),
        (169, 44, 60, 44, 67, -3, 0), (220, 43, 49, 41, 57, -1, 0),
        (276, 35, 39, 38, 46, 0, 0), (327, 31, 34, 35, 39, 0, 0),
        (375, 28, 32, 30, 35, 0, 0), (418, 28, 31, 29, 31, 0, 0),
        (442, 27, 29, 27, 29, 0, 0), (447.9, 24, 26, 24, 26, 0, 0),
    ]
    _joint(part, '膝', knee, frame, 44, 46, 47)
    _shell(part, '陶瓷外壳', frame, profile, segments=40)
    _stripe(part, '踝端分件线', frame, profile, (-.02, 2*pi-.023), (413, 413), 1.3, '淡紫内壳', count=64)
    _stripe(part, '后壳接缝', frame, profile, (4.04, 4.22), (79, 367), 1.25, '淡紫内壳', count=48, raised=.18)


def _shoe(part, side, profile, name, finish):
    """鞋壳截面沿前后分站，跟、足弓、前掌高度和内侧让位可独立调整。"""
    rings = []
    segments = 40
    for depth in _samples(profile, 3):
        center, inner, outer, low, high, arch = _interpolate(profile, depth)
        row = []
        for n in range(segments):
            theta = 2*pi*n/segments
            across, height = cos(theta), sin(theta)
            radius = outer if across > 0 else inner
            if height < 0:
                # 底面有连续的平接触面，向鞋边缘滚圆。
                vertical = low + (high-low)*.23 * max(0, 1 + height/.69)
            else:
                vertical = low + (high-low)*(.23 + .77*height**.74)
                vertical += arch * across * height
            row.append(Vector((side*.001*(center+radius*across), .001*vertical, .001*depth)))
        rings.append(row)
    return _skin(part, part + name, finish, rings, segments)


def _foot(part, ankle, side):
    frame = Frame(ankle, ankle-UP, side)
    _joint(part, '踝', ankle, frame, 28, 30, 33)
    _shoe(part, side, [
        (-65, 44, 10, 12, 1.2, 19, 0), (-62, 43, 22, 25, 0, 21, 0),
        (-53, 43, 26, 30, 0, 23, 0), (-22, 44, 28, 31, 0, 23, 0),
        (6, 45, 25, 30, 0, 19, 0), (39, 49, 29, 31, 0, 18, 0),
        (74, 54, 41, 46, 0, 20, 0), (90, 56, 47, 51.5, 0, 20, 0),
        (105, 56, 46, 49, 0, 18, 0), (119, 53, 35, 34, .5, 13, 0),
        (124, 48, 21, 21, 1.3, 11, 0),
    ], '一体足底', '淡紫内壳')
    _shoe(part, side, [
        (-66, 44, 9, 11, 6, 18, 0), (-63, 43, 20, 23, 5, 32, 0),
        (-56, 43, 26, 29, 5, 52, -2), (-42, 43, 29, 30, 6, 69, -2),
        (-20, 44, 29, 31, 8, 76.1, -3), (1, 46, 28, 32, 7, 72, -4),
        (21, 47, 28, 32, 7, 62, -3), (41, 49, 32, 35, 7, 48, -2),
        (65, 53, 43, 45, 7, 39, -1), (90, 56, 49.965, 54, 6.5, 33, -1),
        (105, 57, 48, 50, 6, 28, 0), (116, 54, 41, 38, 6, 24, 0),
        (121, 51, 30, 29, 7, 21, 0),
    ], '陶瓷脚背', '冷白硬壳')
    digits = (
        ('大趾', 20.1, 103, 144.278, 13.9, 13.5, 13.7),
        ('第二趾', 44, 106, 141.2, 9.5, 12.5, 12.9),
        ('第三趾', 62, 104, 137, 8.4, 11.6, 12.1),
        ('第四趾', 78.2, 100, 130.6, 7.4, 10.9, 11.5),
        ('第五趾', 93.3, 94, 121.9, 7.2, 10.4, 10.9),
    )
    for label, x, start, end, width, height, center in digits:
        base = Vector((side*.001*x, .001*center, .001*start))
        _drum(part, label + '陶瓷趾盖', base, FRONT, side*RIGHT,
              [(0, .72*width), (3, .94*width), (8, width), (end-start-10, .96*width),
               (end-start-4, .83*width), (end-start-1.2, .57*width), (end-start, .25*width)],
              '冷白硬壳', segments=24, ellipse=height/width)


def build_limbs():
    """制作 12 个独立分件，所有尺度均可从控制截面调整。"""
    for side, prefix in ((-1, '左'), (1, '右')):
        shoulder = Vector((side*.112273, 1.321895, -.005562))
        elbow = Vector((side*.292041, 1.174659, -.010438))
        wrist = Vector((side*.445181, 1.049218, -.001393))
        fingertip = Vector((side*.572860, .957913, -.003881))
        hip = Vector((side*.083352, .963242, .042174))
        knee = Vector((side*.056250, .531267, .025534))
        ankle = Vector((side*.039867, .080560, -.012077))
        _upper_arm(prefix+'上臂', shoulder, elbow, side)
        _forearm(prefix+'前臂', elbow, wrist, side)
        _hand(prefix+'手', wrist, fingertip, side)
        _thigh(prefix+'大腿', hip, knee, side)
        _shin(prefix+'小腿', knee, ankle, side)
        _foot(prefix+'脚', ankle, side)
