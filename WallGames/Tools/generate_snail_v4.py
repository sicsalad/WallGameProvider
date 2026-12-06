import bpy, math, os, sys
from mathutils import Vector

# Fantasy snail V3. Generates Blender scene, preview render and FBX.
# Designed for Blender 5.x. Run via GenerateSnail.ps1.
args = sys.argv[sys.argv.index("--")+1:] if "--" in sys.argv else []
fbx = os.path.abspath(args[0]) if args else os.path.abspath("FantasySnail.fbx")
preview = os.path.abspath(args[1]) if len(args)>1 else os.path.join(os.path.dirname(fbx),"FantasySnailPreview.png")
blend = os.path.splitext(fbx)[0]+".blend"
bpy.ops.object.select_all(action="SELECT"); bpy.ops.object.delete(use_global=False)

def material(name, color, rough=.42, metallic=0, subsurface=0):
    m=bpy.data.materials.new(name);m.diffuse_color=(*color,1);m.use_nodes=True
    p=m.node_tree.nodes.get("Principled BSDF")
    p.inputs["Base Color"].default_value=(*color,1)
    p.inputs["Roughness"].default_value=rough
    p.inputs["Metallic"].default_value=metallic
    p.inputs["Subsurface Weight"].default_value=subsurface
    return m

lime=material("Skin | pistachio green",(.48,.69,.19),.47,subsurface=.10)
belly=material("Belly | pale vanilla",(.83,.88,.40),.54)
darkgreen=material("Freckles | olive",(.24,.41,.09),.65)
shellmat=material("Shell | warm terracotta",(.58,.22,.085),.39)
shelllight=material("Shell | amber ridges",(.88,.43,.19),.49)
shelldark=material("Shell | deep grooves",(.32,.095,.075),.62)
def organic_surface(mat, base, dark, light, scale, detail, bump_strength):
    """Blender procedural surface texture; preview in Blender.
    FBX cannot faithfully carry shader nodes: Unity requires texture baking later."""
    nodes=mat.node_tree.nodes
    links=mat.node_tree.links
    bsdf=nodes.get("Principled BSDF")
    tex=nodes.new("ShaderNodeTexNoise")
    tex.inputs["Scale"].default_value=scale
    tex.inputs["Detail"].default_value=detail
    tex.inputs["Roughness"].default_value=.68
    ramp=nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position=.23
    ramp.color_ramp.elements[0].color=(*dark,1)
    ramp.color_ramp.elements[1].position=.76
    ramp.color_ramp.elements[1].color=(*light,1)
    mid=ramp.color_ramp.elements.new(.50)
    mid.color=(*base,1)
    links.new(tex.outputs["Fac"],ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"],bsdf.inputs["Base Color"])
    bump=nodes.new("ShaderNodeBump")
    bump.inputs["Strength"].default_value=bump_strength
    bump.inputs["Distance"].default_value=.025
    links.new(tex.outputs["Fac"],bump.inputs["Height"])
    links.new(bump.outputs["Normal"],bsdf.inputs["Normal"])

organic_surface(lime,(.48,.69,.19),(.23,.43,.09),(.70,.82,.29),7.5,4,.10)
organic_surface(shellmat,(.58,.22,.085),(.27,.075,.035),(.85,.42,.18),17,3,.18)

ivory=material("Eyes | ivory",(.94,.96,.89),.24)
iris=material("Eyes | hazel green",(.26,.41,.10),.28)
black=material("Eyes | dark pupils",(.015,.018,.012),.15)
mouth=material("Mouth | burgundy",(.24,.028,.05),.6)
tongue=material("Mouth | pink",(.92,.26,.34),.48)
shine=material("Highlights",(.99,.99,.96),.16)

def mesh_obj(name,verts,faces,mat,parent=None):
    mesh=bpy.data.meshes.new(name+" mesh");mesh.from_pydata(verts,[],faces);mesh.update()
    obj=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(obj)
    obj.data.materials.append(mat)
    for poly in mesh.polygons:poly.use_smooth=True
    if parent:obj.parent=parent
    return obj

def empty(name,position,parent=None):
    o=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(o)
    o.location=position
    if parent:o.parent=parent
    return o

def sphere(name,position,scale,mat,parent=None,segments=48,rings=32):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments,ring_count=rings,location=position)
    o=bpy.context.object;o.name=name;o.scale=scale
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    o.data.materials.append(mat)
    for p in o.data.polygons:p.use_smooth=True
    if parent:o.parent=parent
    return o

def tube(name,coords,radii,mat,parent=None,resolution=8):
    curve=bpy.data.curves.new(name,"CURVE");curve.dimensions="3D"
    curve.resolution_u=16;curve.bevel_depth=1;curve.bevel_resolution=resolution
    spline=curve.splines.new("POLY");spline.points.add(len(coords)-1)
    for p,co,r in zip(spline.points,coords,radii):
        p.co=(*co,1);p.radius=max(.001,r)
    o=bpy.data.objects.new(name,curve);bpy.context.collection.objects.link(o)
    curve.materials.append(mat)
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active=o;o.select_set(True)
    bpy.ops.object.convert(target="MESH");o.select_set(False)
    for p in o.data.polygons:p.use_smooth=True
    if parent:o.parent=parent
    return o

root=empty("SnailRoot",(0,0,0))
body=empty("BodyPivot",(0,0,0),root)
# Y is forward, Z up. Single sculpted surface forms body, neck and head.
# Ring profile varies continuously rather than joining a sphere onto the body.
verts=[];faces=[];R=112;S=64
for i in range(R+1):
    t=i/R
    y=-1.52+3.00*t
    hump=math.exp(-((t-.39)/.27)**2)
    neck=math.exp(-((t-.83)/.15)**2)
    width=.12+.48*hump+.24*neck
    height=.12+.30*hump+.55*neck
    center=.18+.035*hump+.36*neck
    taper=max(.08,math.sin(math.pi*(.035+.93*t))**.35)
    width*=taper
    for j in range(S):
        a=2*math.pi*j/S
        verts.append((width*math.cos(a),y,center+height*math.sin(a)))
for i in range(R):
    for j in range(S):
        a=i*S+j;b=i*S+(j+1)%S
        faces.append((a,a+S,b+S,b))
faces.append(tuple(range(S)))
faces.append(tuple(reversed([R*S+j for j in range(S)])))
mesh_obj("Continuous sculpted body and neck",verts,faces,lime,body)
sphere("Soft lower foot",(0,-.08,.12),(.57,1.44,.095),belly,body)

# Merge organic head and neck into the sculpted body with voxel remesh.
headShape=sphere("Head sculpt",(0,1.10,.75),(.43,.43,.50),lime,body,64,48)
neckShape=sphere("Neck sculpt",(0,.90,.60),(.34,.38,.55),lime,body,48,32)
bpy.ops.object.select_all(action="DESELECT")
skinParts=[bpy.data.objects["Continuous sculpted body and neck"],headShape,neckShape]
for part in skinParts: part.select_set(True)
bpy.context.view_layer.objects.active=skinParts[0]
bpy.ops.object.join()
joined=bpy.context.object
joined.name="UnifiedOrganicSkin"
joined.data.materials.append(lime.copy())
joined.data.materials[1].name="HeadExpressionMaterial"
joined.data.remesh_voxel_size=.035
bpy.ops.object.voxel_remesh()
for poly in joined.data.polygons: poly.use_smooth=True
smoothmod=joined.modifiers.new("Smooth sculpt","SMOOTH")
smoothmod.factor=1.1
smoothmod.iterations=5
bpy.ops.object.modifier_apply(modifier=smoothmod.name)
head=empty("HeadPivot",(0,0,0),root)
# Facial features lie on the front of the continuous body, not on a detached head sphere.
# Eyes stalks start at the upper forward neck.
for side,sign in [("Left",-1),("Right",1)]:
    stalk=empty(side+"StalkPivot",(sign*.23,1.12,1.12),head)
    coords=[(0,0,0),(sign*.015,.02,.20),(sign*.065,.035,.43),(sign*.115,.05,.67)]
    tube(side+" organic eyestalk",coords,[.085,.079,.070,.075],lime,stalk)
    sphere(side+"Eyeball",(sign*.095,.075,.75),(.235,.22,.235),ivory,stalk)
    sphere(side+"Iris",(sign*.095,.277,.75),(.145,.055,.15),iris,stalk)
    sphere(side+"Pupil",(sign*.095,.318,.75),(.083,.027,.093),black,stalk)
# Facial expressions are painted into the dedicated head texture in Unity.

# Side-view coiled shell, made of a continuous thickening spiral tube.
# Spiral winds in the YZ plane; X is the shell axis. Spiral grows outward
# and tube radius grows with it, yielding a recognizable coiled shell.
shell=empty("ShellPivot",(0,-.48,.91),root)
shell.scale=(1.12,1.12,1.12)
coords=[];radii=[]
N=520
for i in range(N):
    t=i/(N-1)
    a=2*math.pi*(2.15*t+.15)
    rad=.08+(.70*t**1.25)
    coords.append((.04+.04*math.sin(a),rad*math.sin(a),rad*math.cos(a)))
    radii.append((.050+.32*t)*(1-.98*max(0,(t-.965)/.035)))
tube("Single continuous conical shell coil",coords,radii,shellmat,shell,resolution=10)
# The coiled shell itself provides the spiral; no detached side wires or lattice.
# Fine growth lines are provided by the procedural surface shader.
# Olive spots on the neck and side of the body.
for sign in (-1,1):
    for i in range(16):
        t=i/15
        y=.38+.66*t
        z=.35+.16*math.sin(t*math.pi)
        x=sign*(.33-.07*t)
        sphere("Organic freckle", (x,y,z),(.030+.015*(i%3)/2,.019,.028),darkgreen,body,16,12)

# Render-only studio setup. Excluded from FBX.
def point_at(obj,target):
    direction=Vector(target)-obj.location
    obj.rotation_euler=direction.to_track_quat("-Z","Y").to_euler()
bpy.ops.object.camera_add(location=(4.8,5.6,3.0))
cam=bpy.context.object;cam.name="PREVIEW Camera";point_at(cam,(0,0,.92))
cam.data.type="ORTHO";cam.data.ortho_scale=4.4
bpy.context.scene.camera=cam
for name,loc,power,size in [("Key",(2,4,6),900,5),("Fill",(-4,1,3),500,4),("Rim",(0,-4,5),1100,3)]:
    bpy.ops.object.light_add(type="AREA",location=loc)
    light=bpy.context.object;light.name="PREVIEW "+name;light.data.energy=power
    light.data.shape="DISK";light.data.size=size;point_at(light,(0,0,.8))
world=bpy.context.scene.world
world.color=(.12,.14,.18)
scene=bpy.context.scene
scene.render.engine="CYCLES";scene.cycles.samples=48
scene.render.resolution_x=1100;scene.render.resolution_y=900;scene.render.resolution_percentage=100
scene.render.image_settings.file_format="PNG";scene.render.filepath=preview
scene.view_settings.view_transform="AgX"
os.makedirs(os.path.dirname(fbx),exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=blend)
bpy.ops.render.render(write_still=True)
# Prepare UVs for the Unity-generated texture PNGs.
for target_name in ("UnifiedOrganicSkin", "Single continuous conical shell coil"):
    target=bpy.data.objects.get(target_name)
    if target is None: continue
    bpy.ops.object.select_all(action="DESELECT")
    target.select_set(True)
    bpy.context.view_layer.objects.active=target
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(island_margin=.025)
    bpy.ops.object.mode_set(mode="OBJECT")
    if target_name=="UnifiedOrganicSkin":
        # Body retains Smart UV islands; face has its own UV space because
        # material index 1 uses a different texture from the body material.
        mesh=target.data
        uv=mesh.uv_layers.active.data
        # Polygon.center is mesh-local. Face forward is Blender +Y.
        for poly in mesh.polygons:
            p=poly.center
            n=poly.normal
            is_face=(p.y > 1.31 and .48 < p.z < 1.04
                     and abs(p.x) < .39 and n.y > .38)
            poly.material_index=1 if is_face else 0
            if is_face:
                for loop_idx in poly.loop_indices:
                    vertex=mesh.vertices[mesh.loops[loop_idx].vertex_index].co
                    # Dedicated face texture: x=0 -> U=.5, z=.67 -> V=.40.
                    # No UV clamping: preserve topology and detect bad bounds.
                    uv[loop_idx].uv=((vertex.x+.45)/.90,
                                     (vertex.z-.35)/.80)
        face_count=sum(1 for poly in mesh.polygons if poly.material_index==1)
        print("FACE MATERIAL POLYGONS:",face_count)
        if face_count < 20:
            raise RuntimeError("Head face UV selection failed: too few polygons")
        # Save a separate face-only UV image: the full-body diagnostic
        # deliberately overlaps because body and face have separate materials.
        face_uv_path=os.path.join(os.path.dirname(preview),"FantasySnailFaceUV.png")
        print("FACE UV LAYOUT WILL BE:",face_uv_path)
# Export an exact UV wireframe of the full continuous skin mesh.
# Green lines = body/neck, magenta lines = the facial material region.
# This is a diagnostic map, not a texture used by Unity.
def save_uv_layout(mesh, destination, resolution=1024):
    pixels=[0.075,0.085,0.10,1.0]*(resolution*resolution)
    def draw_line(u0,v0,u1,v1,color):
        x0=round(max(0,min(1,u0))*(resolution-1))
        y0=round(max(0,min(1,v0))*(resolution-1))
        x1=round(max(0,min(1,u1))*(resolution-1))
        y1=round(max(0,min(1,v1))*(resolution-1))
        steps=max(abs(x1-x0),abs(y1-y0),1)
        for k in range(steps+1):
            x=round(x0+(x1-x0)*k/steps)
            y=round(y0+(y1-y0)*k/steps)
            offset=4*(y*resolution+x)
            pixels[offset:offset+4]=color
    uv_data=mesh.uv_layers.active.data
    for polygon in mesh.polygons:
        loops=list(polygon.loop_indices)
        color=(1.0,.22,.85,1.0) if polygon.material_index==1 else (.32,.80,.43,1.0)
        for i,loop_index in enumerate(loops):
            next_index=loops[(i+1)%len(loops)]
            a=uv_data[loop_index].uv
            b=uv_data[next_index].uv
            draw_line(a.x,a.y,b.x,b.y,color)
    img=bpy.data.images.new("Snail full body UV layout",width=resolution,height=resolution,alpha=True)
    try:
        img.pixels.foreach_set(pixels)
        img.filepath_raw=destination
        img.file_format="PNG"
        img.save()
    finally:
        bpy.data.images.remove(img)
    print("FULL BODY UV LAYOUT:",destination)

save_uv_layout(
    bpy.data.objects["UnifiedOrganicSkin"].data,
    os.path.join(os.path.dirname(preview),"FantasySnailFullBodyUV.png")
)
# Render face-only UV layout with exact same coordinate space as HeadHappy.png.
def save_face_uv(mesh,destination,resolution=1024):
    pixels=[.075,.085,.10,1.0]*(resolution*resolution)
    def line(a,b):
        x0=round(a.x*(resolution-1));y0=round(a.y*(resolution-1))
        x1=round(b.x*(resolution-1));y1=round(b.y*(resolution-1))
        steps=max(abs(x1-x0),abs(y1-y0),1)
        for t in range(steps+1):
            x=round(x0+(x1-x0)*t/steps)
            y=round(y0+(y1-y0)*t/steps)
            if 0<=x<resolution and 0<=y<resolution:
                off=4*(y*resolution+x)
                pixels[off:off+4]=[1,.22,.85,1]
    uv=mesh.uv_layers.active.data
    for polygon in mesh.polygons:
        if polygon.material_index!=1:continue
        loops=list(polygon.loop_indices)
        for k,idx in enumerate(loops):
            line(uv[idx].uv,uv[loops[(k+1)%len(loops)]].uv)
    img=bpy.data.images.new("Snail face UV",width=resolution,height=resolution,alpha=True)
    try:
        img.pixels.foreach_set(pixels)
        img.filepath_raw=destination
        img.file_format="PNG"
        img.save()
    finally:bpy.data.images.remove(img)
    print("FACE UV LAYOUT:",destination)
face_mesh=bpy.data.objects["UnifiedOrganicSkin"]
save_face_uv(face_mesh.data,os.path.join(os.path.dirname(preview),"FantasySnailFaceUV.png"))
# Diagnostic render: paint ONLY material-index-1 face polygons bright magenta.
# Render after UV/material assignment (the normal preview is rendered earlier).
# Restore the original material before FBX export, so diagnostic color never enters Unity.
face_mesh=bpy.data.objects["UnifiedOrganicSkin"]
original_face_material=face_mesh.data.materials[1]
diagnostic_material=bpy.data.materials.new("DIAGNOSTIC_FACE_MAGENTA")
diagnostic_material.diffuse_color=(1.0,0.0,0.8,1.0)
diagnostic_material.use_nodes=True
diagnostic_nodes=diagnostic_material.node_tree.nodes
diagnostic_nodes.clear()
diagnostic_output=diagnostic_nodes.new("ShaderNodeOutputMaterial")
diagnostic_emission=diagnostic_nodes.new("ShaderNodeEmission")
diagnostic_emission.inputs["Color"].default_value=(1.0,0.0,0.8,1.0)
diagnostic_emission.inputs["Strength"].default_value=1.0
diagnostic_material.node_tree.links.new(diagnostic_emission.outputs["Emission"],diagnostic_output.inputs["Surface"])
diagnostic_path=os.path.join(os.path.dirname(preview),"FantasySnailFaceMaskPreview.png")
try:
    face_mesh.data.materials[1]=diagnostic_material
    scene.render.filepath=diagnostic_path
    bpy.ops.render.render(write_still=True)
    print("FACE MASK PREVIEW:",diagnostic_path)
finally:
    face_mesh.data.materials[1]=original_face_material
    scene.render.filepath=preview
    bpy.data.materials.remove(diagnostic_material)
# Real mouth UV preview on the 3D head (not the magenta mask).
# Blender builds a temporary preview image using the same normalized smile
# coordinates as SnailTextureBuilder.SaveHeadExpression.
# Reuse the exact body shader so the facial material has no visible color seam.
face_preview_material=lime.copy()
face_preview_material.name="TEMP_HEAD_SMILE_PREVIEW"
nodes=face_preview_material.node_tree.nodes
links=face_preview_material.node_tree.links
bsdf=nodes.get("Principled BSDF")
existing_color=bsdf.inputs["Base Color"].links[0].from_socket
texnode=nodes.new("ShaderNodeTexImage")
preview_size=512
smile_pixels=[0.0]*(preview_size*preview_size*4)
for iy in range(preview_size):
    v=(iy+.5)/preview_size
    for ix in range(preview_size):
        u=(ix+.5)/preview_size
        px=(u-.43)/.175
        py=(v-.48)/.12
        curve=.72*px*px-.28
        dist=abs(py-curve)
        alpha=max(0.0,min(1.0,(.12-dist)*22.0))
        alpha*=max(0.0,min(1.0,(1.0-abs(px))*14.0))
        off=(iy*preview_size+ix)*4
        smile_pixels[off:off+4]=(.055,.025,.025,alpha)
smile_image=bpy.data.images.new("TEMP HeadHappy Preview",width=preview_size,height=preview_size,alpha=True)
smile_image.pixels.foreach_set(smile_pixels)
texnode.image=smile_image
mix=nodes.new("ShaderNodeMixRGB")
mix.blend_type="MIX"
links.new(existing_color,mix.inputs[1])
links.new(texnode.outputs["Color"],mix.inputs[2])
links.new(texnode.outputs["Alpha"],mix.inputs[0])
links.new(mix.outputs["Color"],bsdf.inputs["Base Color"])
try:
    face_mesh.data.materials[1]=face_preview_material
    actual_preview=os.path.join(os.path.dirname(preview),"FantasySnailSmileOnHeadPreview.png")
    scene.render.filepath=actual_preview
    bpy.ops.render.render(write_still=True)
    print("SMILE ON HEAD PREVIEW:",actual_preview)
finally:
    face_mesh.data.materials[1]=original_face_material
    scene.render.filepath=preview
    bpy.data.materials.remove(face_preview_material)
    bpy.data.images.remove(smile_image)
# Export only actual character parts, no studio lights/camera.
bpy.ops.object.select_all(action="DESELECT")
for o in bpy.data.objects:
    if o.type=="MESH" or o.name in ("SnailRoot","BodyPivot","HeadPivot","ShellPivot","LeftStalkPivot","RightStalkPivot"):
        o.select_set(True)
bpy.ops.export_scene.fbx(filepath=fbx,use_selection=True,apply_unit_scale=True,
                          add_leaf_bones=False,bake_anim=False,axis_forward="-Z",axis_up="Y")
print("BLEND:",blend);print("PREVIEW:",preview);print("FBX:",fbx)
