"""Stitch the four window-facing photos into the texture used by WindowView."""

import argparse
from pathlib import Path
import sys

import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parent))
from build_room import TEXTURES, read_texture
from room_textures import png

# The matched features are in 576×768 versions of the photographs. They are
# mostly roofs and street lamps so that near-field camera movement has less weight.
TIES = {
    (3, 4): ([(119,338),(324,332),(251,394),(88,354),(72,445)],
             [(299,326),(525,298),(423,376),(273,340),(261,417)]),
    (3, 2): ([(325,332),(537,293),(568,303),(527,353),(514,531)],
             [(66,327),(271,327),(285,338),(273,370),(269,525)]),
    (2, 1): ([(271,327),(285,338),(273,370),(392,296),(433,342)],
             [(116,319),(146,332),(94,372),(253,307),(294,359)]),
}


def rays(points, focal_length):
    xy = np.array(points) - (288,384)
    unit = np.column_stack((xy[:,0],-xy[:,1],np.full(len(xy),focal_length)))
    return unit/np.linalg.norm(unit,axis=1,keepdims=True)


def camera_rotations():
    best = (float('inf'), None, None)
    for focal_length in range(274,385,2):
        error = 0
        rotations = {3: np.eye(3)}
        for (left,right),(left_points,right_points) in TIES.items():
            a = rays(left_points,focal_length)
            b = rays(right_points,focal_length)
            u,_,v = np.linalg.svd(a.T@b)
            rot = u@np.diag((1,1,np.linalg.det(u@v)))@v
            error += np.sum((a-b@rot.T)**2) * focal_length**2
            rotations[right] = rotations[left]@rot
        if error < best[0]:
            best = (error,focal_length,rotations)
    return best[1:]


def bilinear(image,x,y):
    height,width = image.shape[:2]
    x = np.clip(x,0,width-1)
    y = np.clip(y,0,height-1)
    x1,y1 = x.astype(int),y.astype(int)
    x2,y2 = np.minimum(x1+1,width-1),np.minimum(y1+1,height-1)
    dx,dy = (x-x1)[...,None],(y-y1)[...,None]
    return (image[y1,x1]*(1-dx)+image[y1,x2]*dx)*(1-dy)+(image[y2,x1]*(1-dx)+image[y2,x2]*dx)*dy


def stitch(directory):
    focal_length, rotations = camera_rotations()
    yaw,pitch = np.meshgrid(np.radians(np.linspace(-86,86,2048))+ .28,
                            np.radians(np.linspace(42,-53,1024))+.074)
    directions = np.stack((np.sin(yaw)*np.cos(pitch),np.sin(pitch),np.cos(yaw)*np.cos(pitch)),axis=-1)
    result = np.zeros(directions.shape, dtype=np.float32)
    weights = np.zeros(yaw.shape,dtype=np.float32)
    coverage = np.zeros(yaw.shape,dtype=np.float32)

    for index, rotation in rotations.items():
        path, = directory.glob(f'{index}-*.jpg')
        image = read_texture(path)
        height,width = image.shape[:2]
        x,y,z = np.moveaxis(directions@rotation,-1,0)
        forward = np.maximum(z,.0001)
        u,v = 288+focal_length*x/forward,384-focal_length*y/forward
        margin = np.minimum.reduce((u,576-u,v,768-v))
        edge = np.clip(margin/29,0,1)*np.clip(z*5,0,1)
        coverage = np.maximum(coverage,edge)
        # Use a narrow overlap around the center-score seam to keep roof
        # edges and lamp poles legible despite slight changes in viewpoint.
        weight = edge*np.exp(-abs(u-288)*.062)
        active = weight > 1e-10
        color = bilinear(image,u[active]*(width/576),v[active]*(height/768))
        result[active] += color*weight[active,None]
        weights[active] += weight[active]

    sky = np.clip((pitch+.10)/.70,0,1)[...,None]
    fallback = np.array((14,49,135))*(1-sky)+np.array((5,9,67))*sky
    fallback *= np.clip((pitch+.62)/.49,.12,1)[...,None]
    opacity = coverage[...,None]
    colors = result/np.maximum(weights[...,None],1e-10)*opacity+fallback*(1-opacity)
    # The real view is filtered through glass. Lower the phone's night exposure
    # slightly so lamp cores still read against the darker surrounding street.
    png(TEXTURES/'WindowNight.png', colors*.87)
    print(f'Window panorama: 2048×1024, estimated focal length {focal_length}px at matching resolution')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('photo_directory',type=Path)
    args = parser.parse_args(sys.argv[sys.argv.index('--')+1:])
    stitch(args.photo_directory)
