import bpy
import os

scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 0.01
cube = bpy.data.objects['Cube']
cube.name = 'Cagé'
cube.location = (10, 20, 30)
cube.scale = (-2, 1, 1)
cube.modifiers.new('Ignored subdivision', 'SUBSURF').levels = 2
cube.modifiers.new('Ignored copies', 'ARRAY').count = 4
bpy.ops.mesh.primitive_circle_add(vertices=5, fill_type='NGON')
bpy.context.object.name = 'Pentagon'
bpy.ops.mesh.primitive_plane_add()
bpy.context.object.name = 'Open'
bpy.context.object.modifiers.new('Ignored thickness', 'SOLIDIFY')
bpy.ops.wm.save_as_mainfile(filepath=os.environ['BC_FIXTURE'], compress=True)
