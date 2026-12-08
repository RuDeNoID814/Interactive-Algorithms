// =========================================
// ВСПОМОГАТЕЛЬНЫЕ ФУНКЦИИ ДЕМОНСТРАЦИИ СОРТИРОВКИ
// =========================================

window.algoLabSortDemo = {

    // Прокручивает список лога так, чтобы текущий шаг был виден.
    // Вызывается из Blazor после каждого шага показа.
    scrollCurrent: function (container) {
        if (!container) return;

        const row = container.querySelector('[data-current="true"]');
        if (!row) return;

        const viewport = container.getBoundingClientRect();
        const bounds = row.getBoundingClientRect();
        const top = viewport.top + container.clientTop;
        const bottom = top + container.clientHeight;
        // Move only enough to reveal the active line. Instant scrolling avoids
        // queued smooth animations fighting rapid steps and Back/Reset.
        if (bounds.height > container.clientHeight || bounds.top < top) {
            container.scrollTop += bounds.top - top;
        } else if (bounds.bottom > bottom) {
            container.scrollTop += bounds.bottom - bottom;
        }
    },

    // На узком экране двигаем только горизонтальную область массива.
    scrollPointers: function (container) {
        if (!container) return;
        const pointer = container.querySelector('[data-pointer-focus="true"]') || container.querySelector('[data-pointer-index]');
        if (!pointer) { container.scrollLeft = 0; return; }
        const bounds = pointer.getBoundingClientRect();
        const view = container.getBoundingClientRect();
        if (bounds.left < view.left) container.scrollLeft += bounds.left - view.left - 8;
        else if (bounds.right > view.right) container.scrollLeft += bounds.right - view.right + 8;
    },

    // Отдаёт пользователю текстовый файл: внешняя сортировка обещает «записать
    // результат в результирующий файл», и его нужно уметь забрать.
    downloadTextFile: function (fileName, text) {
        const blob = new Blob([text], { type: 'text/plain;charset=utf-8' });
        const url = URL.createObjectURL(blob);

        const link = document.createElement('a');
        link.href = url;
        link.download = fileName;
        document.body.appendChild(link);
        link.click();

        document.body.removeChild(link);
        URL.revokeObjectURL(url);
    }
};
