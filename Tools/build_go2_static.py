"""Bake Unitree's BSD-licensed Go2 COLLADA/URDF into a static Unity visual.

Requires numpy. Run from any directory; never changes controller or physics data.
Source meshes retain their own local transforms, normals and material colors.
"""
from pathlib import Path
import math
import struct
import xml.etree.ElementTree as ET

import numpy as np

PROJECT = Path(__file__).resolve().parents[1]
SOURCE = PROJECT / "Assets/ThirdParty/UnitreeGo2"
OUTPUT = SOURCE / "Go2Standing.go2mesh"
NS = {"c": "http://www.collada.org/2005/11/COLLADASchema"}


def rotation(axis, angle):
    axis = np.asarray(axis, dtype=float)
    axis /= np.linalg.norm(axis)
    x, y, z = axis
    skew = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    result = np.eye(4)
    result[:3, :3] = np.eye(3) * math.cos(angle) + (1 - math.cos(angle)) * np.outer(axis, axis) + math.sin(angle) * skew
    return result


def origin(element):
    result = np.eye(4)
    if element is not None:
        r, p, y = map(float, element.get("rpy", "0 0 0").split())
        result = rotation([0, 0, 1], y) @ rotation([0, 1, 0], p) @ rotation([1, 0, 0], r)
        result[:3, 3] = list(map(float, element.get("xyz", "0 0 0").split()))
    return result


def load_dae(path):
    document = ET.parse(path)
    effects = {}
    for effect in document.findall("c:library_effects/c:effect", NS):
        diffuse = effect.find(".//c:diffuse/c:color", NS)
        effects[effect.get("id")] = tuple(map(float, diffuse.text.split()))
    materials = {m.get("id"): effects[m.find("c:instance_effect", NS).get("url")[1:]]
                 for m in document.findall("c:library_materials/c:material", NS)}
    geometry = {g.get("id"): g.find("c:mesh", NS)
                for g in document.findall("c:library_geometries/c:geometry", NS)}
    result = []

    def visit(node, parent):
        transform = parent.copy()
        for child in node:
            tag = child.tag.split("}")[-1]
            if tag == "matrix":
                transform = transform @ np.fromstring(child.text, sep=" ").reshape(4, 4)
            elif tag == "translate":
                translation = np.eye(4)
                translation[:3, 3] = np.fromstring(child.text, sep=" ")
                transform = transform @ translation
            elif tag == "rotate":
                values = np.fromstring(child.text, sep=" ")
                transform = transform @ rotation(values[:3], math.radians(values[3]))
            elif tag == "scale":
                transform = transform @ np.diag([*np.fromstring(child.text, sep=" "), 1])
        for instance in node.findall("c:instance_geometry", NS):
            mesh = geometry[instance.get("url")[1:]]
            sources = {}
            for source in mesh.findall("c:source", NS):
                accessor = source.find("c:technique_common/c:accessor", NS)
                sources[source.get("id")] = np.fromstring(source.find("c:float_array", NS).text, sep=" ").reshape(-1, int(accessor.get("stride")))
            vertices = {v.get("id"): v.find("c:input[@semantic='POSITION']", NS).get("source")[1:]
                        for v in mesh.findall("c:vertices", NS)}
            bindings = {b.get("symbol"): b.get("target")[1:]
                        for b in instance.findall(".//c:instance_material", NS)}
            if mesh.find("c:polylist", NS) is not None:
                raise ValueError("Expected triangulated official Go2 mesh")
            for triangles in mesh.findall("c:triangles", NS):
                inputs = triangles.findall("c:input", NS)
                stride = max(int(i.get("offset")) for i in inputs) + 1
                indices = np.fromstring(triangles.find("c:p", NS).text, sep=" ", dtype=np.int32).reshape(-1, stride)
                position_input = next(i for i in inputs if i.get("semantic") == "VERTEX")
                normal_input = next(i for i in inputs if i.get("semantic") == "NORMAL")
                pairs, inverse = np.unique(indices[:, [int(position_input.get("offset")), int(normal_input.get("offset"))]], axis=0, return_inverse=True)
                positions = sources[vertices[position_input.get("source")[1:]]][pairs[:, 0], :3]
                normals = sources[normal_input.get("source")[1:]][pairs[:, 1], :3]
                color = materials[bindings[triangles.get("material")]]
                result.append((positions, normals, inverse.reshape(-1, 3), color, transform.copy()))
        for child in node.findall("c:node", NS):
            visit(child, transform)

    for node in document.findall("c:library_visual_scenes/c:visual_scene/c:node", NS):
        visit(node, np.eye(4))
    return result


def build():
    robot = ET.parse(SOURCE / "go2_description.urdf.txt").getroot()
    joints = {j.find("child").get("link"): j for j in robot.findall("joint")}
    frames = {"base": np.eye(4)}

    def frame(name):
        if name not in frames:
            joint = joints[name]
            local = origin(joint.find("origin"))
            # A stable, symmetric standing pose; these transforms are baked once.
            angle = 0.8 if name.endswith("_thigh") else -1.6 if name.endswith("_calf") else 0
            if angle:
                local = local @ rotation(list(map(float, joint.find("axis").get("xyz").split())), angle)
            frames[name] = frame(joint.find("parent").get("link")) @ local
        return frames[name]

    # ROS FLU (X forward, Y left, Z up) -> Unity (X right, Y up, Z forward).
    basis = np.array([[0, -1, 0, 0], [0, 0, 1, 0], [1, 0, 0, 0], [0, 0, 0, 1]], dtype=float)
    cache, groups, all_vertices = {}, {}, []
    vertex_count = 0
    for link in robot.findall("link"):
        for visual in link.findall("visual"):
            mesh = visual.find("geometry/mesh")
            if mesh is None:
                continue
            path = SOURCE / "Meshes" / Path(mesh.get("filename")).name
            if path not in cache:
                cache[path] = load_dae(path)
            for positions, normals, triangles, color, node_transform in cache[path]:
                transform = basis @ frame(link.get("name")) @ origin(visual.find("origin")) @ node_transform
                linear = transform[:3, :3]
                positions = positions @ linear.T + transform[:3, 3]
                normals = normals @ np.linalg.inv(linear)
                normals /= np.maximum(np.linalg.norm(normals, axis=1, keepdims=True), 1e-8)
                # Reflecting coordinates reverses triangle orientation. Reverse
                # indices as well so outward faces still match imported normals.
                if np.linalg.det(linear) < 0:
                    triangles = triangles[:, [0, 2, 1]]
                all_vertices.append(np.hstack([positions, normals]))
                groups.setdefault(color, []).append(triangles + vertex_count)
                vertex_count += len(positions)
    vertices = np.vstack(all_vertices)
    vertices[:, 1] -= vertices[:, 1].min()  # Prefab origin is the standing foot plane.
    with OUTPUT.open("wb") as output:
        output.write(b"GO2M")
        output.write(struct.pack("<II", len(vertices), len(groups)))
        output.write(vertices.astype("<f4").tobytes())
        for color, chunks in groups.items():
            indices = np.concatenate(chunks).astype("<i4").ravel()
            output.write(struct.pack("<4fI", *color, len(indices)))
            output.write(indices.tobytes())
    print(f"Baked {len(vertices):,} vertices, {len(groups)} materials; size {np.ptp(vertices[:, :3], axis=0)} m")
    print(OUTPUT)


if __name__ == "__main__":
    build()
