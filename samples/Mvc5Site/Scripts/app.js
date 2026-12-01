document.addEventListener("DOMContentLoaded", function () {
    // The browser checks (eng/e2e) read this to know the bundle ran.
    window.dragonReady = greet("dragon");
    console.log(window.dragonReady);
});
