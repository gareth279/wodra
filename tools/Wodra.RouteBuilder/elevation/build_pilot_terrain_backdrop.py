"""Sample a bounded LINZ 8 m DEM backdrop for an Alpha.101 pilot section.

The generated file is a scenery-only far-terrain sidecar. It does not replace
or edit route geometry, riding terrain, elevation, or collision data.
Requires rasterio, numpy, and pyproj. LINZ COG requests use HTTP range reads.
"""

import argparse
import json
import math
from pathlib import Path

import numpy as np
import rasterio
from pyproj import Transformer
from rasterio.windows import Window, from_bounds


parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--route-points", type=Path, required=True)
parser.add_argument("--start", type=float, required=True, help="Pilot section start chainage in metres.")
parser.add_argument("--end", type=float, required=True, help="Pilot section end chainage in metres.")
parser.add_argument("--source-sheet", required=True,
    help="Comma-separated LINZ national contour DEM sheets covering the full backdrop (for example CE17,CE18).")
parser.add_argument("--biome", choices=("woodland", "dryland"), required=True,
    help="Shared environment classification used for the bounded vegetation and terrain pilot.")
parser.add_argument("--spacing", type=float, default=100.0, help="Backdrop grid spacing in metres.")
parser.add_argument("--radius", type=float, default=12000.0, help="Backdrop radius from the pilot route, in metres.")
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()

if args.spacing < 25 or args.radius < 1000 or args.end <= args.start:
    raise SystemExit("Spacing must be >=25 m, radius >=1000 m, and end > start.")

route_file = json.loads(args.route_points.read_text(encoding="utf-8"))
route_id = route_file["id"]
points = route_file["points"]
start, end, radius, spacing = args.start, args.end, args.radius, args.spacing
origin_lat, origin_lon = points[0]["latitude"], points[0]["longitude"]
origin_elevation = points[0]["smoothedElevationMeters"]
earth_radius = 6_371_000.0
radians = math.pi / 180.0


def local(lat, lon):
    return (
        (lon - origin_lon) * radians * earth_radius * math.cos(origin_lat * radians),
        -(lat - origin_lat) * radians * earth_radius,
    )


route = []
for point in points:
    x, z = local(point["latitude"], point["longitude"])
    route.append([x, point["smoothedElevationMeters"] - origin_elevation, z, point["distanceMeters"]])

# Match the wrapped route's closing pose without moving its pilot segment.
correction = [route[-1][axis] - route[0][axis] for axis in range(3)]
route_length = float(route_file.get("actualOsmDistanceMeters", points[-1]["distanceMeters"]))
for point in route:
    blend_t = max(0.0, min(1.0, (point[3] / route_length - 0.75) / 0.25))
    blend = blend_t * blend_t * (3.0 - 2.0 * blend_t)
    for axis in range(3):
        point[axis] -= correction[axis] * blend

section = [point for point in route if start - 15 <= point[3] <= end + 15]
if len(section) < 2:
    raise RuntimeError("Pilot section needs at least two route samples.")

x_min = math.floor((min(point[0] for point in section) - radius) / spacing) * spacing
x_max = math.ceil((max(point[0] for point in section) + radius) / spacing) * spacing
z_min = math.floor((min(point[2] for point in section) - radius) / spacing) * spacing
z_max = math.ceil((max(point[2] for point in section) + radius) / spacing) * spacing
columns = round((x_max - x_min) / spacing)
rows = round((z_max - z_min) / spacing)
grid_x, grid_z = np.meshgrid(
    x_min + np.arange(columns + 1) * spacing,
    z_min + np.arange(rows + 1) * spacing,
)
latitudes = origin_lat - grid_z.ravel() / earth_radius / radians
longitudes = origin_lon + grid_x.ravel() / (earth_radius * math.cos(origin_lat * radians)) / radians
to_nztm = Transformer.from_crs("EPSG:4326", "EPSG:2193", always_xy=True)
eastings, northings = to_nztm.transform(longitudes, latitudes)

source_sheets = [sheet.strip().upper() for sheet in args.source_sheet.split(",") if sheet.strip()]
if not source_sheets:
    raise SystemExit("At least one LINZ DEM source sheet is required.")
bounds = (
    float(np.min(eastings)), float(np.min(northings)),
    float(np.max(eastings)), float(np.max(northings)),
)
sampled = np.full(len(eastings), np.nan, dtype=np.float64)
nearest_fallback_samples = 0
for sheet in source_sheets:
    url = (
        "https://nz-elevation.s3.ap-southeast-2.amazonaws.com/"
        f"new-zealand/new-zealand-contour/dem_8m/2193/{sheet}.tiff"
    )
    with rasterio.open(url) as source_dem:
        window = from_bounds(*bounds, transform=source_dem.transform).round_offsets().round_lengths()
        window = window.intersection(Window(0, 0, source_dem.width, source_dem.height))
        if window.width <= 1 or window.height <= 1:
            continue
        source = source_dem.read(1, window=window).astype(np.float64)
        window_transform = source_dem.window_transform(window)
        columns_at = (np.asarray(eastings) - window_transform.c) / window_transform.a - 0.5
        rows_at = (np.asarray(northings) - window_transform.f) / window_transform.e - 0.5
        col0, row0 = np.floor(columns_at).astype(int), np.floor(rows_at).astype(int)
        tx, ty = columns_at - col0, rows_at - row0
        inside = (
            (col0 >= 0) & (row0 >= 0)
            & (col0 + 1 < source.shape[1]) & (row0 + 1 < source.shape[0])
        )
        tile_samples = np.full(len(eastings), np.nan, dtype=np.float64)
        indexes = np.flatnonzero(inside)
        if indexes.size:
            pixels = np.stack((
                source[row0[indexes], col0[indexes]],
                source[row0[indexes], col0[indexes] + 1],
                source[row0[indexes] + 1, col0[indexes]],
                source[row0[indexes] + 1, col0[indexes] + 1],
            ), axis=1)
            weights = np.stack((
                (1 - ty[indexes]) * (1 - tx[indexes]),
                (1 - ty[indexes]) * tx[indexes],
                ty[indexes] * (1 - tx[indexes]),
                ty[indexes] * tx[indexes],
            ), axis=1)
            valid_pixels = np.isfinite(pixels) & (pixels != source_dem.nodata)
            weights = np.where(valid_pixels, weights, 0.0)
            denominator = weights.sum(axis=1)
            tile_samples[indexes] = np.divide(
                (np.where(valid_pixels, pixels, 0) * weights).sum(axis=1), denominator,
                out=np.full(len(indexes), np.nan), where=denominator > 1e-12,
            )

        # Adjacent LINZ COG tiles meet at pixel edges with no bilinear overlap.
        # At that seam each tile can be short one neighbor, leaving a narrow
        # unsampled strip despite valid terrain pixels on either side. Use the
        # closest in-tile pixel only for points where bilinear sampling failed.
        fallback = ~np.isfinite(tile_samples)
        global_columns = np.floor(
            (np.asarray(eastings) - source_dem.transform.c) / source_dem.transform.a
        ).astype(int)
        global_rows = np.floor(
            (np.asarray(northings) - source_dem.transform.f) / source_dem.transform.e
        ).astype(int)
        local_columns = global_columns - int(window.col_off)
        local_rows = global_rows - int(window.row_off)
        nearest_inside = (
            fallback
            & (global_columns >= 0) & (global_columns < source_dem.width)
            & (global_rows >= 0) & (global_rows < source_dem.height)
            & (local_columns >= 0) & (local_columns < source.shape[1])
            & (local_rows >= 0) & (local_rows < source.shape[0])
        )
        nearest_indexes = np.flatnonzero(nearest_inside)
        if nearest_indexes.size:
            nearest_pixels = source[local_rows[nearest_indexes], local_columns[nearest_indexes]]
            valid_nearest = np.isfinite(nearest_pixels) & (nearest_pixels != source_dem.nodata)
            valid_indexes = nearest_indexes[valid_nearest]
            tile_samples[valid_indexes] = nearest_pixels[valid_nearest]
            nearest_fallback_samples += int(valid_nearest.sum())

        use_tile = ~np.isfinite(sampled) & np.isfinite(tile_samples)
        sampled[use_tile] = tile_samples[use_tile]
elevations = sampled.reshape(rows + 1, columns + 1)

# Mask the near route terrain overlap so the far backdrop cannot cover or
# change the rideable corridor's own surface mesh.
cell_x, cell_z = np.meshgrid(
    x_min + (np.arange(columns) + 0.5) * spacing,
    z_min + (np.arange(rows) + 0.5) * spacing,
)
centres_x, centres_z = cell_x.ravel(), cell_z.ravel()
segment_x = np.asarray([point[0] for point in section[:-1]])
segment_z = np.asarray([point[2] for point in section[:-1]])
delta_x = np.diff([point[0] for point in section])
delta_z = np.diff([point[2] for point in section])
segment_lengths2 = delta_x * delta_x + delta_z * delta_z
nearest = np.full(len(centres_x), np.inf)
for first in range(0, len(centres_x), 512):
    last = min(len(centres_x), first + 512)
    t = np.divide(
        (centres_x[first:last, None] - segment_x) * delta_x
        + (centres_z[first:last, None] - segment_z) * delta_z,
        segment_lengths2, out=np.zeros((last - first, len(delta_x))),
        where=segment_lengths2 > 1e-12,
    )
    np.clip(t, 0, 1, out=t)
    projected_x, projected_z = segment_x + t * delta_x, segment_z + t * delta_z
    distance2 = (centres_x[first:last, None] - projected_x) ** 2 + (centres_z[first:last, None] - projected_z) ** 2
    nearest[first:last] = np.sqrt(np.min(distance2, axis=1))

cell_mask = (nearest.reshape(rows, columns) <= radius) & (nearest.reshape(rows, columns) > 620.0)
cell_mask &= (
    np.isfinite(elevations[:-1, :-1]) & np.isfinite(elevations[:-1, 1:])
    & np.isfinite(elevations[1:, :-1]) & np.isfinite(elevations[1:, 1:])
)
valid_elevations = elevations[np.isfinite(elevations)]
chunk = {
    "id": f"far-{route_id}-pilot-linz-8m",
    "originX": x_min,
    "originZ": z_min,
    "columns": columns,
    "rows": rows,
    "nearestRouteDistanceMeters": (start + end) * 0.5,
    "elevationsMeters": [float(value) if np.isfinite(value) else None for value in elevations.ravel()],
    "cellMask": [bool(value) for value in cell_mask.ravel()],
}
data = {
    "id": route_id,
    "biomeProfile": args.biome,
    "pilotSectionStartMeters": start,
    "pilotSectionEndMeters": end,
    "sourceDataset": (
        "New Zealand Contour-Interpolated 8m DEM (2012), Toitū Te Whenua Land Information New Zealand, "
        f"CC BY 4.0; pilot far-terrain sample from {', '.join(source_sheets)} COG tiles"
    ),
    "sourceCrs": "EPSG:2193",
    "spacingMeters": spacing,
    "corridorRadiusMeters": 200.0,
    "chunkSizeMeters": max(x_max - x_min, z_max - z_min),
    "routeStartElevationMeters": origin_elevation,
    "verticalBiasMeters": 0.08,
    "roadClearanceMeters": 0.05,
    "roadClearanceRadiusMeters": 12.0,
    "minimumSourceElevationMeters": float(np.min(valid_elevations)),
    "maximumSourceElevationMeters": float(np.max(valid_elevations)),
    "vertexCount": int(valid_elevations.size),
    "triangleCount": int(np.count_nonzero(cell_mask) * 2),
    "noDataCells": int(cell_mask.size - np.count_nonzero(cell_mask)),
    "interpolatedVertices": 0,
    "nearestFallbackSamples": nearest_fallback_samples,
    "farSpacingMeters": spacing,
    "farRadiusMeters": radius,
    "nearRadiusMeters": 0.0,
    "transitionOverlapMeters": 0.0,
    "farVerticalBiasMeters": 0.6,
    "elevationSamplerVersion": 1,
    "elevationSamplingMethod": (
        "LINZ national 8m contour DEM; bilinear COG sampling with nearest-edge fallback; "
        f"far terrain to {radius:g} m at {spacing:g} m spacing"
    ),
    "chunks": [],
    "farChunks": [chunk],
}

args.output.parent.mkdir(parents=True, exist_ok=True)
args.output.write_text(json.dumps(data, separators=(",", ":")), encoding="utf-8")
print(
    f"Wrote {args.output} size={args.output.stat().st_size / 1024:.0f} KiB "
    f"grid={columns}x{rows} spacing={spacing:.0f}m radius={radius:.0f}m"
)
print(
    f"Source sheets={','.join(source_sheets)}; nearest-edge fallback samples={nearest_fallback_samples}; "
    f"Valid elevation range={valid_elevations.min():.1f}..{valid_elevations.max():.1f}m; "
    f"active cells={int(cell_mask.sum())} triangles={int(cell_mask.sum() * 2)}"
)
