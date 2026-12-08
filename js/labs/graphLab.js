window.algoLabGraph = {
    // Прокрутка к секции задания при переходе по ссылке вида /lab5/traversal#mst.
    scrollToId: function (id) {
        const element = document.getElementById(id);
        if (element) {
            element.scrollIntoView({ behavior: "smooth", block: "start" });
        }
    }
};
