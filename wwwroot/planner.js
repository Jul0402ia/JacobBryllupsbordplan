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

    function start(event) {
        if (event.button !== 0 || drag || root.querySelector('dialog[open]')) return;
        suppressClick = false;
        const guest = event.target.closest('[data-guest]');
        const table = event.target.closest('[data-move]')?.closest('[data-table]');
        if (!guest && !table) return;

        if (guest) {
            drag = { guest, pointer: event.pointerId, startX: event.clientX, startY: event.clientY };
        } else {
            const room = table.closest('[data-room]');
            const point = roomPoint(room, event);
            drag = { table, room, offsetX: point.x - Number(table.dataset.x),
                offsetY: point.y - Number(table.dataset.y), startX: event.clientX,
                startY: event.clientY, pointer: event.pointerId };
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

        if (drag.table) {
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
        completed.guest?.classList.remove('drag-source');
        completed.highlight?.classList.remove('drop-highlight', 'drop-refused');

        if (completed.table) {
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
        if (suppressClick && event.detail > 0) {
            event.preventDefault();
            event.stopImmediatePropagation();
            suppressClick = false;
        }
    }, { ...options, capture: true });
    root.addEventListener('keydown', event => {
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
