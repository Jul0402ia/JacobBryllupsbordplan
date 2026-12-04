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
        const bar = hit.closest('[data-bar-slot]');
        if (bar) return { type: 'bar', node: bar };
        const target = hit.closest('[data-trash], [data-unseat]');
        return target ? { type: target.hasAttribute('data-trash') ? 'trash' : 'unseat', node: target } : {};
    }

    function saveRegion(drag, position) {
        const tableId = Number(drag.region.dataset.table) || null;
        const floorId = Number(drag.region.dataset.danceFloor) || null;
        const { x, y, width, height, angle } = position;
        send('EndRegionDrag', drag.room.dataset.plan, tableId, floorId, x, y, width, height, angle);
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
        const guest = event.target.closest('[data-guest]');
        const regionHandle = event.target.closest('[data-region-handle]');
        const start = { planId: room.dataset.plan, pointer: event.pointerId, startX: event.clientX, startY: event.clientY };
        if (guest) {
            drag = { ...start, guest };
        } else if (regionHandle) {
            const origin = roomPoint(room, event);
            const shape = regionDrag(regionHandle, room, origin);
            drag = { ...start, ...shape, origin, startAngle: pointerAngle(origin, shape.original.x, shape.original.y) };
        }
    }

    function move(event) {
        if (!drag || drag.pointer !== event.pointerId) return;
        if (!drag.active && Math.hypot(event.clientX - drag.startX, event.clientY - drag.startY) < 5) return;
        if (!drag.active) {
            drag.active = true;
            root.setPointerCapture(event.pointerId);
            root.classList.add('dragging');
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
            const dx = point.x - drag.origin.x;
            const dy = point.y - drag.origin.y;
            if (drag.isSide && drag.rotationGesture === undefined) {
                const local = rotatePoint(dx, dy, -angle);
                const across = Math.abs(local.x * drag.hx + local.y * drag.hy);
                const along = Math.abs(local.x * drag.hy - local.y * drag.hx);
                // Keep the first meaningful direction until the pointer is released.
                drag.rotationGesture = along > across;
            }
            drag.next = drag.direction === 'rotate' || drag.rotationGesture
                ? turnRegion(drag, dragAngle(drag, point, x, y, angle))
                : measureRegion(drag, dx, dy);
            drag.region.classList.toggle('size-latched', Boolean(drag.sizeLatched));
            drawRegion(drag.region, drag.next);
        } else {
            drag.ghost.style.transform = `translate(${event.clientX + 13}px, ${event.clientY + 13}px)`;
            drag.highlight?.classList.remove('drop-highlight', 'drop-refused');
            const { node } = targetAt(event);
            drag.highlight = node;
            if (node) {
                const occupied = node.classList.contains('occupied') && node.dataset.guest !== drag.guest.dataset.guest;
                const needsBartender = node.hasAttribute('data-bar-slot') && drag.guest.dataset.bartender !== 'true';
                node.classList.add(occupied || needsBartender ? 'drop-refused' : 'drop-highlight');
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
        completed.guest?.classList.remove('drag-source');
        completed.highlight?.classList.remove('drop-highlight', 'drop-refused');

        if (completed.region) {
            completed.region.classList.remove('size-latched');
            drawRegion(completed.region, completed.original);
            if (!cancelled) saveRegion(completed, completed.next);
        } else if (!cancelled) {
            const { type, node } = targetAt(event);
            send('EndGuestDrag', completed.planId, Number(completed.guest.dataset.guest), type ?? 'invalid',
                type === 'seat' ? Number(node.dataset.seatTable) : type === 'bar' ? Number(node.dataset.barSlot) : null,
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
        const planActions = root.querySelector('.plan-actions[open]');
        if (planActions) {
            if (event.target.closest('.plan-actions-list button')) {
                planActions.open = false;
                planActions.querySelector('summary').focus();
            } else if (!planActions.contains(event.target)) {
                planActions.open = false;
            }
        }
        const room = event.target.closest('[data-room][data-copy]');
        if (room && !suppressClick && !event.target.closest('[data-table]')) {
            const point = roomPoint(room, event);
            event.stopImmediatePropagation();
            send('PlaceCopy', room.dataset.plan, point.x, point.y);
        }
        if (suppressClick && event.detail > 0) {
            event.preventDefault();
            event.stopImmediatePropagation();
            suppressClick = false;
        }
    }, { ...options, capture: true });
    document.addEventListener('keydown', event => {
        if (event.key !== 'Backspace' || event.defaultPrevented || event.repeat || event.isComposing ||
            event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || drag ||
            root.querySelector('dialog[open]')) return;
        const target = event.target;
        if (target instanceof Element &&
            (target.closest('input, textarea, select') || target.isContentEditable)) return;

        const focusedRegion = target instanceof Element ? target.closest('[data-region]') : null;
        if (focusedRegion && !focusedRegion.classList.contains('region-selected')) return;

        const deleteButton = root.querySelector('[data-delete-selected-region]:enabled');
        if (deleteButton) {
            event.preventDefault();
            deleteButton.click();
        }
    }, options);
    root.addEventListener('keydown', event => {
        if (event.key === 'Escape') {
            const copying = root.querySelector('[data-room][data-copy]');
            if (copying) send('CancelCopy', copying.dataset.plan);
        }
        const handle = event.target.closest('[data-region-handle]');
        const directions = { ArrowLeft: [-8, 0], ArrowRight: [8, 0], ArrowUp: [0, -8], ArrowDown: [0, 8] };
        if (handle && directions[event.key]) {
            event.preventDefault();
            const room = handle.closest('[data-room]');
            if (room.dataset.copy) return;
            const geometry = regionDrag(handle, room);
            const [dx, dy] = directions[event.key];
            if (geometry.direction === 'rotate') {
                if (dx) saveRegion(geometry, turnRegion(geometry, geometry.original.angle + Math.sign(dx) * 5));
            } else if (geometry.isSide && event.shiftKey && dx) {
                saveRegion(geometry, turnRegion(geometry, geometry.original.angle + Math.sign(dx) * 5));
            } else {
                saveRegion(geometry, measureRegion(geometry, dx, dy));
            }
        }
        if (event.key === ' ' && (handle || event.target.closest('[data-seat], [data-bar-slot]'))) event.preventDefault();
    }, options);

    connections.set(root, {
        dispose() {
            if (drag) finish({ pointerId: drag.pointer }, true);
            listeners.abort();
        },
        sync() {
            const dialog = root.querySelector('[data-dialog]');
            if (dialog && !dialog.open) {
                dialogTrigger ??= document.activeElement;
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
