"""Remove only embedded image copies already extracted byte-for-byte by Unity.
Preserves all other FBX records, including mesh, skeleton and bind-pose data.
Use on staging copies, never on download originals.
"""
import argparse,hashlib,struct
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('characters',type=Path)
a=p.parse_args()
for file in sorted(a.characters.rglob('*.fbx')):
 b=file.read_bytes()
 assert b.startswith(b'Kaydara FBX Binary') and struct.unpack_from('<I',b,23)[0]==7700
 external={hashlib.sha256(f.read_bytes()).hexdigest() for f in (file.parent/'Textures').rglob('*') if f.is_file() and f.suffix!='.meta'}
 removed=[]
 def read(pos,parent=''):
  end,count,length,nlen=struct.unpack_from('<QQQB',b,pos)
  if not end:return None
  name=b[pos+25:pos+25+nlen]
  start=pos+25+nlen
  props=b[start:start+length]
  children=[];cur=start+length
  while cur<end-25:
   node=read(cur,name)
   if node is None:break
   children.append(node);cur=node['old_end']
  if name==b'Content' and parent==b'Video' and props:
   assert props[0:1]==b'R'
   size=struct.unpack_from('<I',props,1)[0]
   if size:
    assert hashlib.sha256(props[5:5+size]).hexdigest() in external, 'No identical external texture for '+str(file)
    removed.append(size)
    return dict(drop=True,old_end=end)
  return dict(name=name,count=count,props=props,children=children,old_end=end,terminated=end>start+length)
 nodes=[];pos=27
 while True:
  node=read(pos)
  if node is None:break
  nodes.append(node);pos=node['old_end']
 if not removed:continue
 out=bytearray(b[:27])
 def write(n):
  if n.get('drop'):return
  start=len(out);out.extend(bytes(25));out.extend(n['name']);out.extend(n['props'])
  for c in n['children']:write(c)
  if n['terminated']:out.extend(bytes(25))
  struct.pack_into('<QQQB',out,start,len(out),n['count'],len(n['props']),len(n['name']))
 for n in nodes:write(n)
 out.extend(b[pos:])
 file.write_bytes(out)
 print(file.name, len(b),'->',len(out),'bytes;',len(removed),'images externalized')
