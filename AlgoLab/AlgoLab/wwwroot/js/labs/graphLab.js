window.algoLabGraph = {
    connect(svg, receiver) {
        const listeners = new AbortController();
        const options = { signal: listeners.signal };
        let gesture;
        let pending;
        let sending;
        let suppressClick = false;

        function point(event) {
            const transform = svg.getScreenCTM();
            return transform
                ? new DOMPoint(event.clientX, event.clientY).matrixTransform(transform.inverse())
                : null;
        }

        function send(action) {
            pending = action;
            if (sending) return;

            sending = true;
            requestAnimationFrame(async () => {
                try {
                    while (pending) {
                        const args = pending;
                        pending = undefined;
                        await receiver.invokeMethodAsync("PointerAction", ...args);
                    }
                } catch (error) {
                    if (!listeners.signal.aborted) console.error(error);
                } finally {
                    sending = false;
                }
            });
        }

        function release() {
            if (!gesture) return;
            const id = gesture.pointerId;
            gesture = undefined;
            delete svg.dataset.graphDragging;
            if (svg.hasPointerCapture(id)) svg.releasePointerCapture(id);
        }

        function cancel() {
            if (gesture?.dragged) send(["cancel", 0, 0, 0]);
            release();
        }

        svg.addEventListener("pointerdown", event => {
            if (gesture || !event.isPrimary || event.button !== 0) return;
            suppressClick = false;

            const vertex = event.target.closest("[data-graph-vertex]");
            const placing = svg.dataset.graphPlace === "true" && event.target === svg;
            if (!vertex && !placing) return;

            const start = point(event);
            if (!start) return;
            gesture = {
                pointerId: event.pointerId,
                id: vertex ? Number(vertex.dataset.graphVertex) : 0,
                offsetX: vertex ? Number(vertex.dataset.graphX) - start.x : 0,
                offsetY: vertex ? Number(vertex.dataset.graphY) - start.y : 0,
                clientX: event.clientX,
                clientY: event.clientY,
                placing,
                dragged: false
            };
        }, options);

        svg.addEventListener("pointermove", event => {
            if (!gesture || event.pointerId !== gesture.pointerId || gesture.placing) return;
            if (!gesture.dragged) {
                if (Math.hypot(event.clientX - gesture.clientX, event.clientY - gesture.clientY) < 4) return;
                gesture.dragged = true;
                svg.dataset.graphDragging = "true";
                svg.setPointerCapture(gesture.pointerId);
            }
            const position = point(event);
            if (position) {
                send(["preview", gesture.id, Math.round(position.x + gesture.offsetX),
                    Math.round(position.y + gesture.offsetY)]);
            }
        }, options);

        window.addEventListener("pointerup", event => {
            if (!gesture || event.pointerId !== gesture.pointerId) return;
            const position = point(event);
            if (gesture.dragged && position) {
                suppressClick = true;
                send(["move", gesture.id, Math.round(position.x + gesture.offsetX),
                    Math.round(position.y + gesture.offsetY)]);
            } else if (gesture.placing && event.target === svg && position &&
                Math.hypot(event.clientX - gesture.clientX, event.clientY - gesture.clientY) < 4) {
                suppressClick = true;
                send(["place", 0, Math.round(position.x), Math.round(position.y)]);
            }
            release();
        }, options);

        function cancelPointer(event) {
            if (gesture?.pointerId === event.pointerId) cancel();
        }

        svg.addEventListener("pointercancel", cancelPointer, options);
        svg.addEventListener("lostpointercapture", cancelPointer, options);
        svg.addEventListener("pointerleave", () => {
            if (gesture && !gesture.dragged) release();
        }, options);
        window.addEventListener("blur", cancel, options);
        svg.addEventListener("click", event => {
            if (!suppressClick || event.detail === 0) return;
            suppressClick = false;
            event.stopImmediatePropagation();
        }, { ...options, capture: true });

        return {
            dispose() {
                listeners.abort();
                pending = undefined;
                release();
            }
        };
    }
};
