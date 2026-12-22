"""Optional development fixture generator. Run in factory Blender 5.3."""
import bpy
import os
import math

cube = bpy.data.objects['Cube']
cube.name = 'Baked'
cube.location = (8, 4, 3)
cube.scale = (2, 1, 1)
cube.rotation_euler.z = math.pi/2
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
array = cube.modifiers.new('Applied array', 'ARRAY')
array.count = 2
bpy.ops.object.modifier_apply(modifier=array.name)
cube.modifiers.new('Ignored subdivision', 'SUBSURF')
cube.location = (11, 22, 33)
cube.rotation_euler.y = math.pi/4
cube.scale = (-2, 4, 3)
parent = bpy.data.objects.new('Parent', None)
bpy.context.scene.collection.objects.link(parent)
parent.location = (90, 90, 90)
cube.parent = parent
nested = bpy.data.collections.new('Nested')
bpy.context.collection.children.link(nested)
instance = cube.copy()
instance.name = 'Shared'
nested.objects.link(instance)
instance.location = (80, 80, 80)
bpy.ops.wm.save_as_mainfile(filepath=os.environ['BC_FIXTURE'], compress=False)
