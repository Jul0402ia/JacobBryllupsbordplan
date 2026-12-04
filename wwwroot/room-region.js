const clamp = (value, min, max) => Math.min(Math.max(value, min), Math.max(min, max));

export function snappedAngle(angle, latched) {
    const stop = Math.round(angle / 90) * 90;
    const snapped = Math.abs(angle - stop) <= (latched ? 8 : 4);
    return { angle: snapped ? stop : angle, snapped };
}

export function rotatePoint(x, y, angle) {
    const radians = angle * Math.PI / 180;
    const cos = Math.cos(radians);
    const sin = Math.sin(radians);
    return { x: x * cos - y * sin, y: x * sin + y * cos };
}

export function regionDrag(handle, room, point) {
    const region = handle.closest('[data-region]');
    const original = {
        x: Number(region.dataset.x), y: Number(region.dataset.y),
        width: Number(region.dataset.width), height: Number(region.dataset.height),
        angle: Number(region.dataset.angle)
    };
    let hx = Number(handle.dataset.hx);
    let hy = Number(handle.dataset.hy);
    const direction = handle.dataset.regionHandle;
    if (direction === 'edge') {
        const offset = rotatePoint(point.x - original.x, point.y - original.y, -original.angle);
        const horizontal = Math.abs(offset.x / original.width) > Math.abs(offset.y / original.height);
        hx = horizontal ? Math.sign(offset.x) : 0;
        hy = horizontal ? 0 : Math.sign(offset.y);
    }
    return {
        region, room, widthFactor: Number(region.dataset.widthFactor),
        heightFactor: Number(region.dataset.heightFactor), margin: Number(region.dataset.margin),
        direction, startWidth: Number(region.dataset.startWidth), startHeight: Number(region.dataset.startHeight),
        hx, hy, original, isSide: Math.abs(hx) + Math.abs(hy) === 1
    };
}

function extents(width, height, angle, drag) {
    width *= drag.widthFactor;
    height *= drag.heightFactor;
    const { x, y } = rotatePoint(1, 0, angle);
    return {
        bx: (width * Math.abs(x) + height * Math.abs(y)) / 2,
        by: (width * Math.abs(y) + height * Math.abs(x)) / 2
    };
}

function fit(geometry, drag) {
    const bounds = drag.room.viewBox.baseVal;
    const { bx, by } = extents(geometry.width, geometry.height, geometry.angle, drag);
    const scale = Math.min(1, (bounds.width - 2 * drag.margin) / (2 * bx), (bounds.height - 2 * drag.margin) / (2 * by));
    return {
        ...geometry, width: geometry.width * scale, height: geometry.height * scale,
        x: clamp(geometry.x, bx * scale + drag.margin, bounds.width - bx * scale - drag.margin),
        y: clamp(geometry.y, by * scale + drag.margin, bounds.height - by * scale - drag.margin)
    };
}

export function turnRegion(drag, angle) {
    return fit({ ...drag.original, angle }, drag);
}

export function measureRegion(drag, dx, dy) {
    const { original, room, region, direction, hx, hy } = drag;
    const { x, y, width, height, angle } = original;
    if (direction === 'move') return fit({ ...original, x: x + dx, y: y + dy }, drag);

    const motion = rotatePoint(dx, dy, -angle);
    const minWidth = Number(region.dataset.minWidth);
    const minHeight = Number(region.dataset.minHeight);
    let nextWidth = Math.max(minWidth, width + hx * motion.x);
    let nextHeight = Math.max(minHeight, height + hy * motion.y);
    if (hx && hy) {
        const scale = Math.max(minWidth / width, minHeight / height,
            1 + (hx * motion.x * width + hy * motion.y * height) / (width ** 2 + height ** 2));
        nextWidth = width * scale;
        nextHeight = height * scale;
    }

    function at(fraction) {
        const dw = (nextWidth - width) * fraction;
        const dh = (nextHeight - height) * fraction;
        const offset = rotatePoint(hx * dw / 2, hy * dh / 2, angle);
        return { x: x + offset.x, y: y + offset.y, width: width + dw, height: height + dh, angle };
    }
    function inside(candidate) {
        const { bx, by } = extents(candidate.width, candidate.height, angle, drag);
        const bounds = room.viewBox.baseVal;
        const tolerance = 0.001;
        return candidate.x - bx - drag.margin >= -tolerance && candidate.y - by - drag.margin >= -tolerance &&
            candidate.x + bx + drag.margin <= bounds.width + tolerance && candidate.y + by + drag.margin <= bounds.height + tolerance;
    }
    const tolerance = drag.sizeLatched ? 11 : 6;
    const canSnapWidth = !hx || Math.abs(nextWidth - drag.startWidth) <= tolerance;
    const canSnapHeight = !hy || Math.abs(nextHeight - drag.startHeight) <= tolerance;
    if (canSnapWidth && canSnapHeight) {
        const snappedWidth = hx ? drag.startWidth : width;
        const snappedHeight = hy ? drag.startHeight : height;
        const offset = rotatePoint(hx * (snappedWidth - width) / 2, hy * (snappedHeight - height) / 2, angle);
        const candidate = { x: x + offset.x, y: y + offset.y, width: snappedWidth, height: snappedHeight, angle };
        if (snappedWidth >= minWidth && snappedHeight >= minHeight && inside(candidate)) {
            drag.sizeLatched = true;
            return candidate;
        }
    }
    drag.sizeLatched = false;
    if (inside(at(1))) return at(1);

    // Keep the opposite edge or corner fixed when meeting a wall.
    let low = 0;
    let high = 1;
    for (let step = 0; step < 28; step++) {
        const mid = (low + high) / 2;
        if (inside(at(mid))) low = mid;
        else high = mid;
    }
    return at(low);
}

export function drawRegion(region, { x, y, width, height, angle }) {
    region.setAttribute('transform', `translate(${x} ${y}) rotate(${angle})`);
    const barProfile = region.querySelector('[data-bar-profile]');
    if (barProfile) {
        barProfile.setAttribute('transform', `scale(${width / 100} ${height / 100})`);
    } else {
        for (const surface of region.querySelectorAll('.region-surface, .region-edge')) {
            if (surface.tagName === 'ellipse') {
                surface.setAttribute('rx', width / 2);
                surface.setAttribute('ry', height / 2);
            } else {
                surface.setAttribute('x', -width / 2);
                surface.setAttribute('y', -height / 2);
                surface.setAttribute('width', width);
                surface.setAttribute('height', height);
            }
        }
    }
    const label = region.querySelector('.region-label');
    label.setAttribute('transform', `translate(0 ${height * Number(label.dataset.labelOffset)}) rotate(${-angle})`);
    region.querySelector('[data-bar-slot]')?.setAttribute('transform', `translate(0 ${height * .16}) rotate(${-angle})`);
    for (const handle of region.querySelectorAll('[data-hx]')) {
        const markY = height * Number(handle.dataset.markY) + Number(handle.dataset.offsetY ?? 0);
        handle.setAttribute('transform', `translate(${width * Number(handle.dataset.markX)} ${markY})`);
    }
    for (const seat of region.querySelectorAll('[data-seat]')) {
        const x = width * Number(seat.dataset.chairRx);
        const y = height * Number(seat.dataset.chairRy);
        seat.setAttribute('transform', `translate(${x} ${y}) rotate(${-angle}) scale(${seat.dataset.chairScale})`);
        seat.querySelector('.chair-frame').setAttribute('transform', `rotate(${angle + Number(seat.dataset.chairFacing)})`);
    }
    const decorScale = Math.min(1, width / 95, height / 55);
    for (const artwork of region.querySelectorAll('[data-decor-x]')) {
        const x = width * Number(artwork.dataset.decorX);
        const y = height * Number(artwork.dataset.decorY);
        // Artwork remains in the furniture's coordinate space and turns with it.
        const angle = artwork.dataset.decorAngle ?? 0;
        const scale = decorScale * Number(artwork.dataset.decorScale ?? 1);
        artwork.setAttribute('transform', `translate(${x} ${y}) rotate(${angle}) scale(${scale})`);
    }
}
