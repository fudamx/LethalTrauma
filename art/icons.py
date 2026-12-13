import os
import bpy as b, math as m
from mathutils import Vector
b.ops.wm.read_factory_settings(use_empty=True)
s=b.context.scene;s.render.engine='CYCLES';s.cycles.use_denoising=False;s.cycles.samples=36;s.render.film_transparent=True;s.render.resolution_x=s.render.resolution_y=320;s.render.resolution_percentage=100
s.world=b.data.worlds.new("Sky");s.world.color=(.5,.55,.65)
def point(o):o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()
b.ops.object.camera_add(location=(3,-6,5));c=s.camera=b.context.object;c.data.type='ORTHO';c.data.ortho_scale=3.35;point(c)
for pos,power in [((-3,-4,6),750),((4,3,4),950)]:
 b.ops.object.light_add(type='AREA',location=pos);o=b.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=4;point(o)
def mat(name,rgb):
 a=b.data.materials.new(name);a.diffuse_color=(*rgb,1);return a
paper=mat('gauze',(.9,.77,.53)); red=mat('oxide',(.62,.021,.006));dark=mat('rubber',(.026,.023,.02));wood=mat('wood',(.68,.24,.036));metal=mat('steel',(.28,.31,.34));gold=mat('seam',(.44,.25,.08))
def finish(col,r=.02):
 o=b.context.object;o.data.materials.append(col);q=o.modifiers.new('edge','BEVEL');q.width=r;q.segments=3;return o
def box(pos,size,col,r=.02):
 b.ops.mesh.primitive_cube_add(size=1,location=pos);o=b.context.object;o.dimensions=size;b.ops.object.transform_apply(location=False,rotation=False,scale=True);return finish(col,r)
def cyl(r,h,z,col):
 b.ops.mesh.primitive_cylinder_add(vertices=64,radius=r,depth=h,location=(0,0,z));finish(col,.012)
def render(name):
 s.render.filepath=os.path.join(os.path.dirname(os.path.abspath(__file__)),name+'.png');b.ops.render.render(write_still=True)
 for o in list(s.objects):
  if o.type=='MESH':b.data.objects.remove(o,do_unlink=True)
cyl(.91,1.29,0,paper);cyl(.93,.42,0,red);cyl(.365,.04,.65,gold);cyl(.305,.046,.654,dark)
for r in [.41,.48,.56,.63,.7,.77,.84,.89]:
 b.ops.mesh.primitive_torus_add(major_radius=r,minor_radius=.014,location=(0,0,.645));finish(paper,.002)
for z in [-.58,-.52,.52,.58]:cyl(.916,.015,z,gold)
box((0,-.939,0),(.38,.026,.13),paper);box((0,-.94,0),(.13,.027,.38),paper)
box((.9,-.6,-.61),(.96,.62,.06),paper)
render('Bandage')
c.data.ortho_scale=3.6;c.location=(3,-3,7);point(c)
for x in [-.37,.37]:
 box((x,0,0),(.53,3.05,.23),wood,.06)
 for dx in [-.16,.16]:box((x+dx,0,.116),(.014,2.9,.008),gold)
 for y in [-1.34,1.34]:
  b.ops.mesh.primitive_cylinder_add(vertices=16,radius=.065,depth=.03,location=(x,y,.12));finish(dark)
for y in [-.94,.94]:
 box((0,y,0),(1.4,.37,.36),paper,.05)
 for d in [-.14,.14]:box((0,y+d,.18),(1.32,.022,.012),gold)
 box((.27,y,.2),(.35,.38,.07),metal);box((.27,y,.24),(.2,.25,.03),dark)
box((0,0,0),(1.4,.4,.32),red)
box((0,0,.17),(.32,.11,.02),paper);box((0,0,.17),(.11,.32,.02),paper)
render('Splint')
