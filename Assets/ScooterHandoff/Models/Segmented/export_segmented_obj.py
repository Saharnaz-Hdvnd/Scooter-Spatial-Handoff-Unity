import json
from pathlib import Path

source = Path('/Users/saharnaz/Downloads/Scooter Spatial Handoff/UnityProject-Second-Edition/Assets/ScooterHandoff/Models/FullScan/1_Scan.obj')
source_mtl = source.with_suffix('.mtl')
segmentation = Path('output/scooter-model-label-preview/scooter-part-segmentation.json')
out = Path('output/unity-scooter-segmentation-import')
obj_out = out / 'Scooter_Segmented.obj'
mtl_out = out / 'Scooter_Segmented.mtl'
labels_out = out / 'Scooter_PartLabels.json'

vertices=[]; texcoords=[]; normals=[]; faces=[]; face_lines=[]
source_face_ids=[]
source_face_id=0
for line in source.read_text(errors='replace').splitlines():
    if line.startswith('v '):
        vertices.append([float(x) for x in line.split()[1:4]])
    elif line.startswith('vt '):
        texcoords.append(line)
    elif line.startswith('vn '):
        normals.append(line)
    elif line.startswith('f '):
        entries=line.split()[1:]
        if len(entries)<3: continue
        # Keep the original OBJ face ID on every triangle produced by fan triangulation.
        for i in range(1,len(entries)-1):
            faces.append((entries[0],entries[i],entries[i+1]))
            source_face_ids.append(source_face_id)
        source_face_id += 1

# The viewer crops the scan's low room/floor sheet using this same height cutoff.
y_min=min(v[1] for v in vertices)
kept=[]; kept_face_indices=[]; face_centers=[]
def position(face_entry):
    vi=int(face_entry.split('/')[0]); vi=vi-1 if vi>0 else len(vertices)+vi
    return vertices[vi]
for original_index, face in enumerate(faces):
    a,b,c=[position(e) for e in face]
    cy=(a[1]+b[1]+c[1])/3
    if cy < y_min + .08: continue
    kept.append(face)
    kept_face_indices.append(source_face_ids[original_index])
    face_centers.append([(a[i]+b[i]+c[i])/3 for i in range(3)])

seg=json.loads(segmentation.read_text())
part_names=['handlebar','latch','pin','saddle','seatpost-clamp']
part_material={'handlebar':'Handlebar','latch':'FoldingLatch','pin':'LatchPin','saddle':'Saddle','seatpost-clamp':'SeatpostClamp'}
colors={'ScooterBase':(0.82,0.84,0.87),'Handlebar':(0.92,0.20,0.25),'FoldingLatch':(0.12,0.46,0.92),'LatchPin':(1.00,0.66,0.12),'Saddle':(0.10,0.72,0.40),'SeatpostClamp':(0.58,0.34,0.88)}
face_parts={}
for pid in part_names:
    for index in seg['parts'][pid]['faces'].get('0',[]):
        face_parts[int(index)]=part_material[pid]

# Floor-contact the cropped scooter and center its footprint around the Unity origin.
used_indices=[]
for face in kept:
    used_indices.extend(int(e.split('/')[0]) - 1 if int(e.split('/')[0])>0 else len(vertices)+int(e.split('/')[0]) for e in face)
coords=[vertices[i] for i in used_indices]
center_x=(min(v[0] for v in coords)+max(v[0] for v in coords))/2
center_z=(min(v[2] for v in coords)+max(v[2] for v in coords))/2
floor_y=min(v[1] for v in coords)

with obj_out.open('w') as f:
    f.write('# Cropped scooter scan with part regions grouped into Unity materials.\nmtllib Scooter_Segmented.mtl\no Scooter_Segmented\n')
    for v in vertices: f.write(f'v {v[0]-center_x:.7f} {v[1]-floor_y:.7f} {v[2]-center_z:.7f}\n')
    for item in texcoords: f.write(item+'\n')
    for item in normals: f.write(item+'\n')
    # Write one contiguous face block per material so Unity imports stable submesh slots.
    for mat in colors:
        f.write(f'usemtl {mat}\n')
        for i,face in enumerate(kept):
            if face_parts.get(kept_face_indices[i], 'ScooterBase') != mat:
                continue
            f.write('f '+' '.join(face)+'\n')

with mtl_out.open('w') as f:
    f.write('# Materials for the scooter segmentation preview.\n')
    for name,color in colors.items():
        f.write(f'newmtl {name}\nKd {color[0]} {color[1]} {color[2]}\nKa 0.25 0.25 0.25\nKs 0.06 0.06 0.06\nNs 12\nd 1\nillum 2\n')
        if name=='ScooterBase':
            f.write('map_Kd tex_u1_v1_diffuse.jpg\nmap_Bump tex_u1_v1_normal.jpg\n')
        f.write('\n')

labels=[]
for pid in part_names:
    ids={int(i) for i in seg['parts'][pid]['faces'].get('0',[])}
    kept_centers=[face_centers[i] for i,original_index in enumerate(kept_face_indices) if original_index in ids]
    if not kept_centers: continue
    c=[sum(point[axis] for point in kept_centers)/len(kept_centers) for axis in range(3)]
    pos=[c[0]-center_x,c[1]-floor_y,c[2]-center_z]
    labels.append({'id':pid,'label':seg['parts'][pid]['label'],'color':seg['parts'][pid]['color'],'position':pos})
labels_out.write_text(json.dumps({'labels':labels},indent=2)+'\n')
# Keep a copy of the face-index mapping next to the Unity model.
(out/'scooter-part-segmentation.json').write_text(json.dumps(seg,indent=2)+'\n')
print('kept triangles:',len(kept),'materials:',{x:sum(1 for original_index in kept_face_indices if face_parts.get(original_index)==x) for x in colors if x!='ScooterBase'},'floor y:',floor_y,'bounds center:',center_x,center_z)
print(labels_out.read_text())
