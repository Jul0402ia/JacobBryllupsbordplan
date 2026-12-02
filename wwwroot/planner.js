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

    function danceStart(handle, room) {
        const dance = handle.closest('[data-dance]');
        return {
            dance, room, direction: handle.dataset.danceHandle,
            hx: Number(handle.dataset.hx), hy: Number(handle.dataset.hy),
            original: {
                x: Number(dance.dataset.x), y: Number(dance.dataset.y),
                width: Number(dance.dataset.width), height: Number(dance.dataset.height)
            }
        };
    }

    function measureDance(drag, dx, dy) {
        const { original, room, dance, direction, hx, hy } = drag;
        const { x, y, width, height } = original;
        const bounds = room.viewBox.baseVal;
        const minWidth = Number(dance.dataset.minWidth);
        const minHeight = Number(dance.dataset.minHeight);
        const clamp = (value, min, max) => Math.min(max, Math.max(min, value));
        if (direction === 'move') {
            return { x: clamp(x + dx, 0, bounds.width - width), y: clamp(y + dy, 0, bounds.height - height), width, height };
        }

        const sx = hx === 0.5 ? 0 : hx === 0 ? -1 : 1;
        const sy = hy === 0.5 ? 0 : hy === 0 ? -1 : 1;
        const maxWidth = sx === -1 ? x + width : bounds.width - x;
        const maxHeight = sy === -1 ? y + height : bounds.height - y;
        let nextWidth = sx ? clamp(width + sx * dx, minWidth, maxWidth) : width;
        let nextHeight = sy ? clamp(height + sy * dy, minHeight, maxHeight) : height;
        if (sx && sy) {
            // Project the pointer movement onto the diagonal, keeping the opposite corner fixed.
            const scale = clamp(1 + (sx * dx * width + sy * dy * height) / (width ** 2 + height ** 2),
                Math.max(minWidth / width, minHeight / height), Math.min(maxWidth / width, maxHeight / height));
            nextWidth = width * scale;
            nextHeight = height * scale;
        }
        return {
            x: sx < 0 ? x + width - nextWidth : x,
            y: sy < 0 ? y + height - nextHeight : y,
            width: nextWidth, height: nextHeight
        };
    }

    function drawDance(dance, { x, y, width, height }) {
        dance.setAttribute('transform', `translate(${x} ${y})`);
        const surface = dance.querySelector('.dance-surface');
        surface.setAttribute('width', width);
        surface.setAttribute('height', height);
        const label = dance.querySelector('.dance-label');
        label.setAttribute('x', width / 2);
        label.setAttribute('y', height / 2);
        for (const handle of dance.querySelectorAll('[data-hx]'))
            handle.setAttribute('transform', `translate(${width * Number(handle.dataset.hx)} ${height * Number(handle.dataset.hy)})`);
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
        const danceHandle = event.target.closest('[data-dance-handle]');
        const movingChair = seat && !event.target.closest('[data-seat-avatar]');
        const start = { pointer: event.pointerId, startX: event.clientX, startY: event.clientY };
        if (danceHandle) {
            drag = { ...start, ...danceStart(danceHandle, room), origin: roomPoint(room, event) };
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
                startAngle: Math.atan2(point.y - Number(table.dataset.y), point.x - Number(table.dataset.x))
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
        const radians = Math.atan2(point.y - Number(drag.table.dataset.y), point.x - Number(drag.table.dataset.x));
        const rawAngle = drag.initialAngle + (radians - drag.startAngle) * 180 / Math.PI;
        const closestStop = Math.round(rawAngle / 90) * 90;
        const distance = Math.abs(rawAngle - closestStop);
        drag.snap = distance <= (drag.snap ? 8 : 4);
        drag.angle = drag.snap ? closestStop : rawAngle;
        drag.group.setAttribute('transform', `rotate(${drag.angle}) scale(${drag.table.dataset.scale})`);
        drag.group.querySelector('[data-upright]').setAttribute('transform', `rotate(${-drag.angle})`);
        for (const seat of drag.group.querySelectorAll('[data-seat]')) {
            seat.setAttribute('transform', `translate(${seat.dataset.chairX} ${seat.dataset.chairY}) rotate(${-drag.angle})`);
        }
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

        if (drag.dance) {
            const point = roomPoint(drag.room, event);
            drag.next = measureDance(drag, point.x - drag.origin.x, point.y - drag.origin.y);
            drawDance(drag.dance, drag.next);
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

        if (completed.dance) {
            drawDance(completed.dance, completed.original);
            if (!cancelled) {
                const { x, y, width, height } = completed.next;
                send('EndDanceDrag', x, y, width, height);
            }
        } else if (completed.rotating || completed.chair) {
            const { table, group, chair, initialAngle, initialTransform } = completed;
            group.setAttribute('transform', initialTransform);
            group.querySelector('[data-upright]').setAttribute('transform', `rotate(${-initialAngle})`);
            for (const seat of group.querySelectorAll('[data-seat]')) {
                seat.setAttribute('transform', `translate(${seat.dataset.chairX} ${seat.dataset.chairY}) rotate(${-initialAngle})`);
            }
            if (!cancelled) {
                if (chair) send('EndChairDrag', Number(table.dataset.table), Number(chair.dataset.seat), completed.x, completed.y);
                else send('EndRotation', Number(table.dataset.table), completed.angle);
            }
        } else if (completed.table) {
            // Restore the server-rendered transform until the validated drop is saved.
            completed.table.setAttribute('transform', `translate(${completed.table.dataset.x} ${completed.table.dataset.y})`);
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
        const handle = event.target.closest('[data-dance-handle]');
        const directions = { ArrowLeft: [-8, 0], ArrowRight: [8, 0], ArrowUp: [0, -8], ArrowDown: [0, 8] };
        if (handle && directions[event.key]) {
            event.preventDefault();
            const room = handle.closest('[data-room]');
            if (room.dataset.copy) return;
            const { x, y, width, height } = measureDance(danceStart(handle, room), ...directions[event.key]);
            send('EndDanceDrag', x, y, width, height);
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
