import bpy, math, os, sys
from mathutils import Vector

# Blender background generator: no external addons.
args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
output = os.path.abspath(args[0]) if args else os.path.abspath("FantasySnail.fbx")
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)

def mat(name, color, rough=.35, metallic=0):
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1)
    m.use_nodes=True
    p=m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value=(*color,1)
    p.inputs["Roughness"].default_value=rough
    p.inputs["Metallic"].default_value=metallic
    return m

skin=mat("01 Apricot skin",(.95,.33,.13),.44)
belly=mat("02 Golden cream",(.99,.68,.30),.53)
purple=mat("03 Royal violet shell",(.29,.10,.55),.28)
cyan=mat("04 Turquoise inlay",(.06,.68,.70),.26,.14)
gold=mat("05 Warm gold",(.95,.56,.10),.28,.25)
white=mat("06 Warm ivory",(.95,.95,.89),.22)
iris=mat("07 Emerald iris",(.06,.38,.32),.25)
black=mat("08 Midnight pupil",(.018,.014,.032),.20)
pink=mat("09 Rosy cheeks",(.93,.18,.22),.48)

def smooth(obj):
    for p in obj.data.polygons:p.use_smooth=True
    return obj

def uv(name, loc, scale, material, segments=48, rings=32, parent=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=rings, location=loc)
    o=bpy.context.object;o.name=name;o.scale=scale
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    o.data.materials.append(material);smooth(o)
    if parent:o.parent=parent
    return o

def tube(name, points, radii, material, sides=16, parent=None):
    # Curve bevel gives a continuous smooth variable-radius sculpted surface.
    c=bpy.data.curves.new(name,"CURVE");c.dimensions="3D";c.resolution_u=24
    c.bevel_depth=1;c.bevel_resolution=4
    s=c.splines.new("POLY");s.points.add(len(points)-1)
    for p,co,r in zip(s.points,points,radii):
        p.co=(*co,1);p.radius=r
    o=bpy.data.objects.new(name,c);bpy.context.collection.objects.link(o)
    c.materials.append(material)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.convert(target="MESH");o.select_set(False)
    smooth(o)
    if parent:o.parent=parent
    return o

def pivot(name,loc,parent=None):
    o=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(o)
    o.location=loc
    if parent:o.parent=parent
    return o

root=pivot("SnailRoot",(0,0,0))
body=pivot("BodyPivot",(0,0,0),root)
# Custom longitudinal mesh: no intersecting sphere seams along the body.
verts=[];faces=[]; rings=64;sides=48
for i in range(rings+1):
    t=i/rings
    y=-1.24+2.55*t
    width=(.16+.54*math.sin(math.pi*max(.001,min(.999,t))**.62)**.7)
    height=.19+.18*math.sin(math.pi*t)
    center_z=.28+.035*math.sin(math.pi*t)
    for j in range(sides):
        a=j*2*math.pi/sides
        verts.append((width*math.cos(a),y,center_z+height*math.sin(a)))
for i in range(rings):
    for j in range(sides):
        a=i*sides+j;b=i*sides+(j+1)%sides
        faces.append((a,b,b+sides,a+sides))
faces.extend([tuple(reversed(range(sides))),tuple(rings*sides+j for j in range(sides))])
mesh=bpy.data.meshes.new("BodySculpt");mesh.from_pydata(verts,[],faces);mesh.update()
obj=bpy.data.objects.new("SculptedBody",mesh);bpy.context.collection.objects.link(obj)
obj.parent=body;obj.data.materials.append(skin);smooth(obj)
uv("Foot", (0,0,.16),(.64,1.31,.16),belly,parent=body)

head=pivot("HeadPivot",(0,.90,.48),root)
uv("Face",(0,.17,.22),(.47,.47,.44),skin,parent=head)
for sign,side in [(-1,"Left"),(1,"Right")]:
    x=sign*.30
    stalk=pivot(side+"StalkPivot",(x,.14,.53),head)
    tube(side+"CurvedStalk",[(0,0,0),(sign*.02,0,.22),(sign*.055,.02,.49),(sign*.065,.07,.70)],
         [.072,.068,.064,.06],skin,parent=stalk)
    uv(side+"Eyeball",(sign*.065,.08,.75),(.23,.21,.23),white,parent=stalk)
    uv(side+"Iris",(sign*.065,.270,.75),(.145,.055,.15),iris,parent=stalk)
    uv(side+"Pupil",(sign*.065,.315,.75),(.079,.035,.092),black,parent=stalk)
    uv(side+"Glint",(sign*.03,.345,.807),(.032,.016,.034),white,parent=stalk)
    uv(side+"Cheek",(sign*.35,.46,.17),(.11,.055,.065),pink,parent=head)
smile=[(x*.22,.59-.07*(x*x),.10+.07*x*x) for x in [-1+i/30*2 for i in range(31)]]
tube("Smile",smile,[.018]*len(smile),black,parent=head)

shell=pivot("ShellPivot",(0,-.34,.83),root)
# True volumetric shell coil; the radius and tube thickness increase smoothly.
points=[];radii=[]
for i in range(280):
    t=i/279
    angle=math.pi*4.25*t
    rad=.035+.49*t
    points.append((.02+.11*math.sin(angle),-.06+rad*math.sin(angle),.13+rad*math.cos(angle)))
    radii.append(.035+.37*t)
tube("OrganicShellCoil",points,radii,purple,parent=shell)
# Raised decorative inlays on each visible side, following a spiral.
for sign,name,material in [(-1,"LeftGoldenSpiral",gold),(1,"RightTurquoiseSpiral",cyan)]:
    points=[];r=[]
    for i in range(210):
        t=i/209;a=math.pi*3.75*t
        rad=.03+.52*t
        points.append((sign*(.39+.05*t),-.06+rad*math.sin(a),.13+rad*math.cos(a)))
        r.append(.018+.018*t)
    tube(name,points,r,material,parent=shell)
# Subtle decorative shell pearls
for i in range(12):
    a=2*math.pi*i/12
    uv("ShellPearl_%02d"%i,(.42,.48*math.sin(a),.13+.48*math.cos(a)),
       (.025,.025,.025),gold,segments=16,rings=12,parent=shell)

# Export objects with stable names for Unity animation wiring.
os.makedirs(os.path.dirname(output),exist_ok=True)
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=output, use_selection=True,
    apply_unit_scale=True, add_leaf_bones=False, bake_anim=False,
    axis_forward="-Z",axis_up="Y")
print("Generated:",output)
