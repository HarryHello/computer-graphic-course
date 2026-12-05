"""Export the playable modules from InkshiftFirstMarksBay.blend."""

import math
import sys
from pathlib import Path

import bpy
from mathutils import Matrix, Vector


def export_module(name, parts, world_to_module, directory):
    """Bake the bevels and join parts, preserving the named material slots."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    bpy.ops.object.select_all(action="DESELECT")
    copies = []
    for source in parts:
        evaluated = source.evaluated_get(depsgraph)
        mesh = bpy.data.meshes.new_from_object(evaluated, depsgraph=depsgraph)
        mesh.transform(world_to_module @ evaluated.matrix_world)
        copy = bpy.data.objects.new(source.name, mesh)
        bpy.context.scene.collection.objects.link(copy)
        copy.select_set(True)
        copies.append(copy)
    bpy.context.view_layer.objects.active = copies[0]
    bpy.ops.object.join()
    module = bpy.context.view_layer.objects.active
    module.name = module.data.name = name
    bpy.ops.export_scene.fbx(
        filepath=str(directory / f"{name}.fbx"),
        use_selection=True,
        object_types={"MESH"},
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        path_mode="STRIP",
    )
    bpy.data.objects.remove(module, do_unlink=True)


def main():
    directory = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
    directory.mkdir(parents=True, exist_ok=True)
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]

    wall = [
        obj for obj in meshes
        if obj.name.startswith(("BackPlate", "Bolt"))
        and -5.2 < obj.location.x < 0 and obj.location.y > 10.2 and obj.location.z < 4
    ]
    bpy.ops.mesh.primitive_cube_add(size=1, location=(-2.6, 10.45, 2))
    backing = bpy.context.object
    backing.scale = (5.2, 0.1, 4)
    backing.data.materials.append(bpy.data.materials["DarkSteel"])
    export_module("Panel Bay", [*wall, backing], Matrix.Translation((2.6, -10.4, 0)), directory)
    bpy.data.objects.remove(backing, do_unlink=True)

    plate = bpy.data.objects["NearDeckPlate"]
    bolts = [
        obj for obj in meshes
        if obj.name.startswith("DeckBolt")
        and abs(obj.location.x - plate.location.x) < plate.dimensions.x / 2
        and abs(obj.location.y - plate.location.y) < plate.dimensions.y / 2
    ]
    plate_top = plate.location + Vector((0, 0, plate.dimensions.z / 2))
    normalization = Matrix.Diagonal((1 / plate.dimensions.x, 1 / plate.dimensions.y, 1, 1))
    export_module("Deck Plate", [plate, *bolts], normalization @ Matrix.Translation(-plate_top), directory)

    lamp = [
        obj for obj in meshes
        if obj.name.startswith(("WallLamp", "WallLens"))
        and obj.location.x < 0 and abs(obj.location.y + 4) < 0.01
    ]
    orient_lamp = Matrix.Rotation(-math.pi / 2, 4, "Z")
    export_module("Wall Lamp", lamp, orient_lamp @ Matrix.Translation((6, 4, -5.9)), directory)

    slats = [obj for obj in meshes if obj.name.startswith("ShutterSlat")]
    bottom = min(obj.location.z - obj.dimensions.z / 2 for obj in slats)
    top = max(obj.location.z + obj.dimensions.z / 2 for obj in slats)
    normalization = Matrix.Diagonal((1 / slats[0].dimensions.x, 1, 1 / (top - bottom), 1))
    origin = (0, -slats[0].location.y, -(top + bottom) / 2)
    export_module("Shutter Slats", slats, normalization @ Matrix.Translation(origin), directory)


if __name__ == "__main__":
    main()
