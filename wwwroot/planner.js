import { drawRegion, measureRegion, regionDrag, rotatePoint, snappedAngle, turnRegion } from './room-region.js';

const connections = new WeakMap();

export function connect(root, planner) {
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let drag;
    let suppressClick = false;
    let dialogTrigger;

    function roomPoint(room, event) {
        return new DOMPoint(event.clientX, event.clientY).matrixTransform(room.getScreenCTM().inverse());
    }

    function targetAt(event) {
        const hit = document.elementFromPoint(event.clientX, event.clientY);
        if (!hit || !root.contains(hit)) return {};
        const seat = hit.closest('[data-seat]');
        if (seat) return { type: 'seat', node: seat };
        const target = hit.closest('[data-trash], [data-unseat]');
        return target ? { type: target.hasAttribute('data-trash') ? 'trash' : 'unseat', node: target } : {};
    }

    function saveRegion(drag, position) {
        const tableId = Number(drag.region.dataset.table) || null;
        const { x, y, width, height, angle } = position;
        send('EndRegionDrag', tableId, x, y, width, height, angle);
    }

    function positionChairs(table, x, y, angle) {
        const scale = Number(table.dataset.scale);
        for (const seat of table.querySelectorAll('[data-seat]')) {
            const point = seat.hasAttribute('data-room-x')
                ? rotatePoint((Number(seat.dataset.roomX) - x) / scale, (Number(seat.dataset.roomY) - y) / scale, -angle)
                : { x: seat.dataset.chairX, y: seat.dataset.chairY };
            seat.setAttribute('transform', `translate(${point.x} ${point.y}) rotate(${-angle})`);
        }
    }

    function pointerAngle(point, x, y) {
        return Math.atan2(point.y - y, point.x - x) * 180 / Math.PI;
    }

    function dragAngle(drag, point, x, y, initialAngle) {
        const rawAngle = initialAngle + pointerAngle(point, x, y) - drag.startAngle;
        const result = snappedAngle(rawAngle, drag.snap);
        drag.snap = result.snapped;
        return result.angle;
    }

    function start(event) {
        if (event.button !== 0 || drag || root.querySelector('dialog[open]')) return;
        suppressClick = false;
        const room = root.querySelector('[data-room]');
        if (!room || room.dataset.copy) return;
        const seat = event.target.closest('[data-seat]');
        const handle = event.target.closest('[data-rotate]');
        const table = event.target.closest('[data-table]');
        const guest = event.target.closest('[data-guest]');
        const regionHandle = event.target.closest('[data-region-handle]');
        const movingChair = seat && !(event.shiftKey && guest);
        const start = { pointer: event.pointerId, startX: event.clientX, startY: event.clientY };
        if (regionHandle) {
            const shape = regionDrag(regionHandle, room);
            const origin = roomPoint(room, event);
            drag = { ...start, ...shape, origin, startAngle: pointerAngle(origin, shape.original.x, shape.original.y) };
        } else if (handle || movingChair) {
            const group = table.querySelector('[data-turn-group]');
            const point = roomPoint(room, event);
            const local = roomPoint(group, event);
            drag = {
                ...start, table, room, group, chair: movingChair ? seat : null,
                rotating: Boolean(handle), initialTransform: group.getAttribute('transform'),
                offsetX: movingChair ? local.x - Number(seat.dataset.chairX) : 0,
                offsetY: movingChair ? local.y - Number(seat.dataset.chairY) : 0,
                initialAngle: Number(table.dataset.angle),
                startAngle: pointerAngle(point, Number(table.dataset.x), Number(table.dataset.y))
            };
        } else if (guest) {
            drag = { ...start, guest };
        } else if (event.target.closest('[data-move]')) {
            const point = roomPoint(room, event);
            drag = { ...start, table, room, offsetX: point.x - Number(table.dataset.x),
                offsetY: point.y - Number(table.dataset.y) };
        }
    }

    function turn(event) {
        const point = roomPoint(drag.room, event);
        const x = Number(drag.table.dataset.x);
        const y = Number(drag.table.dataset.y);
        drag.angle = dragAngle(drag, point, x, y, drag.initialAngle);
        drag.group.setAttribute('transform', `rotate(${drag.angle}) scale(${drag.table.dataset.scale})`);
        drag.group.querySelector('[data-upright]').setAttribute('transform', `rotate(${-drag.angle})`);
        positionChairs(drag.table, x, y, drag.angle);
    }

    function move(event) {
        if (!drag || drag.pointer !== event.pointerId) return;
        if (!drag.active && Math.hypot(event.clientX - drag.startX, event.clientY - drag.startY) < 5) return;
        if (!drag.active) {
            drag.active = true;
            root.setPointerCapture(event.pointerId);
            root.classList.add('dragging');
            if (drag.chair) {
                const marker = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
                marker.setAttribute('class', 'chair-home-marker');
                marker.setAttribute('cx', drag.chair.dataset.homeX);
                marker.setAttribute('cy', drag.chair.dataset.homeY);
                marker.setAttribute('r', 12);
                drag.group.insertBefore(marker, drag.chair);
                drag.homeMarker = marker;
            }
            if (drag.guest) {
                drag.ghost = document.createElement('div');
                drag.ghost.className = 'drag-ghost';
                drag.ghost.textContent = drag.guest.dataset.name;
                document.body.append(drag.ghost);
                drag.guest.classList.add('drag-source');
            }
        }
        event.preventDefault();

        if (drag.region) {
            const point = roomPoint(drag.room, event);
            const { x, y, angle } = drag.original;
            drag.next = drag.direction === 'rotate'
                ? turnRegion(drag, dragAngle(drag, point, x, y, angle))
                : measureRegion(drag, point.x - drag.origin.x, point.y - drag.origin.y);
            drawRegion(drag.region, drag.next);
        } else if (drag.rotating) {
            turn(event);
        } else if (drag.chair) {
            const point = roomPoint(drag.group, event);
            drag.x = point.x - drag.offsetX;
            drag.y = point.y - drag.offsetY;
            const homeX = Number(drag.chair.dataset.homeX);
            const homeY = Number(drag.chair.dataset.homeY);
            drag.chairSnapped = Math.hypot(drag.x - homeX, drag.y - homeY) <= (drag.chairSnapped ? 16 : 10);
            if (drag.chairSnapped) {
                drag.x = homeX;
                drag.y = homeY;
            }
            drag.homeMarker.classList.toggle('snapped', drag.chairSnapped);
            drag.chair.setAttribute('transform', `translate(${drag.x} ${drag.y}) rotate(${-drag.initialAngle})`);
        } else if (drag.table) {
            const point = roomPoint(drag.room, event);
            const { width, height } = drag.room.viewBox.baseVal;
            const bx = Number(drag.table.dataset.bx);
            const by = Number(drag.table.dataset.by);
            drag.x = Math.min(width - bx, Math.max(bx, point.x - drag.offsetX));
            drag.y = Math.min(height - by, Math.max(by, point.y - drag.offsetY));
            drag.table.setAttribute('transform', `translate(${drag.x} ${drag.y})`);
            positionChairs(drag.table, drag.x, drag.y, Number(drag.table.dataset.angle));
        } else {
            drag.ghost.style.transform = `translate(${event.clientX + 13}px, ${event.clientY + 13}px)`;
            drag.highlight?.classList.remove('drop-highlight', 'drop-refused');
            const { node } = targetAt(event);
            drag.highlight = node;
            if (node) {
                const occupied = node.classList.contains('occupied') && node.dataset.guest !== drag.guest.dataset.guest;
                node.classList.add(occupied ? 'drop-refused' : 'drop-highlight');
            }
        }
    }

    function finish(event, cancelled = false) {
        if (!drag || drag.pointer !== event.pointerId) return;
        const completed = drag;
        drag = undefined;
        if (!completed.active) return;

        suppressClick = true;
        root.classList.remove('dragging');
        completed.ghost?.remove();
        completed.homeMarker?.remove();
        completed.guest?.classList.remove('drag-source');
        completed.highlight?.classList.remove('drop-highlight', 'drop-refused');

        if (completed.region) {
            drawRegion(completed.region, completed.original);
            if (!cancelled) saveRegion(completed, completed.next);
        } else if (completed.rotating || completed.chair) {
            const { table, group, chair, initialAngle, initialTransform } = completed;
            group.setAttribute('transform', initialTransform);
            group.querySelector('[data-upright]').setAttribute('transform', `rotate(${-initialAngle})`);
            positionChairs(table, Number(table.dataset.x), Number(table.dataset.y), initialAngle);
            if (!cancelled) {
                if (chair) send('EndChairDrag', Number(table.dataset.table), Number(chair.dataset.seat), completed.x, completed.y);
                else send('EndRotation', Number(table.dataset.table), completed.angle);
            }
        } else if (completed.table) {
            // Restore the server-rendered transform until the validated drop is saved.
            completed.table.setAttribute('transform', `translate(${completed.table.dataset.x} ${completed.table.dataset.y})`);
            positionChairs(completed.table, Number(completed.table.dataset.x), Number(completed.table.dataset.y), Number(completed.table.dataset.angle));
            if (!cancelled) send('EndTableDrag', Number(completed.table.dataset.table), completed.x, completed.y);
        } else if (!cancelled) {
            const { type, node } = targetAt(event);
            send('EndGuestDrag', Number(completed.guest.dataset.guest), type ?? 'invalid',
                type === 'seat' ? Number(node.dataset.seatTable) : null,
                type === 'seat' ? Number(node.dataset.seat) : null);
        }
    }

    function send(method, ...args) {
        planner.invokeMethodAsync(method, ...args).catch(error => console.error(error));
    }

    root.addEventListener('pointerdown', start, options);
    window.addEventListener('pointermove', move, options);
    window.addEventListener('pointerup', finish, options);
    window.addEventListener('pointercancel', event => finish(event, true), options);
    root.addEventListener('lostpointercapture', event => finish(event, true), options);
    root.addEventListener('click', event => {
        const room = event.target.closest('[data-room][data-copy]');
        if (room && !suppressClick && !event.target.closest('[data-table]')) {
            const point = roomPoint(room, event);
            event.stopImmediatePropagation();
            send('PlaceCopy', point.x, point.y);
        }
        if (suppressClick && event.detail > 0) {
            event.preventDefault();
            event.stopImmediatePropagation();
            suppressClick = false;
        }
    }, { ...options, capture: true });
    root.addEventListener('keydown', event => {
        if (event.key === 'Escape' && root.querySelector('[data-room][data-copy]')) send('CancelCopy');
        if (event.key === 'Home' && event.target.closest('[data-seat]')) event.preventDefault();
        const handle = event.target.closest('[data-region-handle]');
        const directions = { ArrowLeft: [-8, 0], ArrowRight: [8, 0], ArrowUp: [0, -8], ArrowDown: [0, 8] };
        if (handle && directions[event.key]) {
            event.preventDefault();
            const room = handle.closest('[data-room]');
            if (room.dataset.copy) return;
            const geometry = regionDrag(handle, room);
            if (geometry.direction === 'rotate') {
                const sign = Math.sign(directions[event.key][0]);
                if (sign) saveRegion(geometry, turnRegion(geometry, geometry.original.angle + sign * (event.shiftKey ? 1 : 5)));
            } else {
                saveRegion(geometry, measureRegion(geometry, ...directions[event.key]));
            }
        }
        if (event.target.closest('[data-rotate]') && ['ArrowLeft', 'ArrowRight'].includes(event.key)) event.preventDefault();
        if (event.target.closest('[data-move]') && [' ', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(event.key)
            || event.target.closest('[data-seat]') && event.key === ' ') event.preventDefault();
    }, options);

    connections.set(root, {
        dispose() {
            if (drag) finish({ pointerId: drag.pointer }, true);
            listeners.abort();
        },
        sync() {
            const dialog = root.querySelector('[data-dialog]');
            if (dialog && !dialog.open) {
                dialogTrigger = document.activeElement;
                dialog.addEventListener('cancel', event => event.preventDefault(), options);
                dialog.showModal();
            } else if (!dialog && dialogTrigger) {
                if (dialogTrigger.isConnected) dialogTrigger.focus();
                dialogTrigger = undefined;
            }
        }
    });
}

export function syncDialog(root) {
    connections.get(root)?.sync();
}

export function disconnect(root) {
    connections.get(root)?.dispose();
    connections.delete(root);
}
