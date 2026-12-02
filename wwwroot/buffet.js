const connections = new WeakMap();

export function connect(root, buffet) {
    const listeners = new AbortController();
    const options = { signal: listeners.signal };
    let drag;
    let suppressClick = false;

    function pointOn(stage, event) {
        return new DOMPoint(event.clientX, event.clientY).matrixTransform(stage.getScreenCTM().inverse());
    }

    root.addEventListener('pointerdown', event => {
        if (event.button !== 0 || drag) return;
        suppressClick = false;
        const item = event.target.closest('[data-dish]');
        const stage = item?.closest('[data-buffet-stage]');
        if (!stage || stage.dataset.buffetLocked) return;
        const point = pointOn(stage, event);
        drag = {
            item, stage, pointer: event.pointerId, startX: event.clientX, startY: event.clientY,
            offsetX: point.x - Number(item.dataset.x), offsetY: point.y - Number(item.dataset.y)
        };
    }, options);

    window.addEventListener('pointermove', event => {
        if (!drag || drag.pointer !== event.pointerId) return;
        if (!drag.active) {
            if (Math.hypot(event.clientX - drag.startX, event.clientY - drag.startY) < 5) return;
            drag.active = true;
            root.setPointerCapture(event.pointerId);
            root.classList.add('dragging');
        }
        event.preventDefault();
        const point = pointOn(drag.stage, event);
        const { width, height } = drag.stage.viewBox.baseVal;
        const halfWidth = Number(drag.item.dataset.halfWidth);
        const halfHeight = Number(drag.item.dataset.halfHeight);
        drag.x = Math.min(width - halfWidth, Math.max(halfWidth, point.x - drag.offsetX));
        drag.y = Math.min(height - halfHeight, Math.max(halfHeight, point.y - drag.offsetY));
        drag.item.setAttribute('transform', `translate(${drag.x} ${drag.y})`);
    }, options);

    function finish(event, cancelled = false) {
        if (!drag || drag.pointer !== event.pointerId) return;
        const completed = drag;
        drag = undefined;
        if (!completed.active) return;
        suppressClick = true;
        root.classList.remove('dragging');
        const { item } = completed;
        item.setAttribute('transform', `translate(${item.dataset.x} ${item.dataset.y})`);
        if (!cancelled) buffet.invokeMethodAsync('EndDrag', Number(item.dataset.dish), completed.x, completed.y)
            .catch(error => console.error(error));
    }

    window.addEventListener('pointerup', finish, options);
    window.addEventListener('pointercancel', event => finish(event, true), options);
    root.addEventListener('lostpointercapture', event => finish(event, true), options);
    root.addEventListener('click', event => {
        if (!suppressClick || event.detail === 0) return;
        suppressClick = false;
        event.preventDefault();
        event.stopImmediatePropagation();
    }, { ...options, capture: true });
    root.addEventListener('keydown', event => {
        if (event.target.closest('[data-buffet-stage]:not([data-buffet-locked]) [data-dish]') &&
            [' ', 'ArrowUp', 'ArrowDown', 'ArrowLeft', 'ArrowRight'].includes(event.key)) event.preventDefault();
    }, options);
    connections.set(root, listeners);
}

export function disconnect(root) {
    connections.get(root)?.abort();
    connections.delete(root);
}
