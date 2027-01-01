// L'aide montre une page à la fois. Son adresse, écrite par HelpAddress.cs, dit laquelle, et l'aspect choisi dans Préau.
"use strict";

const root = document.documentElement;
const look = new URLSearchParams(location.search);
const pages = [...document.querySelectorAll("article")];
const links = [...document.querySelectorAll("nav a")];
const listen = document.getElementById("ecouter");
let reading = null;

function applyLook() {
    const isDark = look.get("theme") === "Dark" || (look.get("theme") !== "Light" && matchMedia("(prefers-color-scheme: dark)").matches);
    root.classList.toggle("sombre", isDark);
    root.classList.toggle("dyslexique", look.get("font") === "OpenDyslexic");
    root.classList.toggle("espace", look.has("spaced"));
    if (isDark) {
        for (const image of document.querySelectorAll("main img:not(.photo)")) {
            image.src = image.src.replace(/\.png$/, "-sombre.png");
        }
    }

    // L'aide de l'élève, ouverte depuis celle de Gestion, garde le même aspect.
    for (const link of links.filter(l => l.pathname !== location.pathname)) {
        link.search = location.search;
    }
}

function showPage() {
    stop();
    const target = document.getElementById(location.hash.slice(1)) ?? pages[0];
    const page = target.closest("article") ?? pages[0];
    for (const other of pages) {
        other.hidden = other !== page;
    }

    for (const link of links) {
        link.ariaCurrent = link.hash === `#${page.id}` ? "page" : null;
    }

    document.title = `${page.querySelector("h1").textContent}, aide de Préau`;
    target.scrollIntoView();
}

/** Une voix de ce PC si possible : les autres ont besoin d'Internet. */
function findVoice() {
    const voices = speechSynthesis.getVoices().filter(v => v.lang.startsWith("fr"));
    return voices.find(v => v.localService) ?? voices[0];
}

function read() {
    const page = pages.find(p => !p.hidden);
    reading = new SpeechSynthesisUtterance([...page.querySelectorAll("h1, h2, p, li")].map(e => e.textContent.replace(/[.\s]*$/, ".")).join(" "));
    reading.voice = findVoice();
    reading.lang = "fr-FR";
    reading.rate = 0.95;
    reading.onend = e => e.target === reading && stop();
    speechSynthesis.speak(reading);
    listen.textContent = "Arrêter";
}

function stop() {
    reading = null;
    speechSynthesis.cancel();
    listen.textContent = "Écouter la page";
}

function offerVoice() {
    listen.hidden = !findVoice();
}

applyLook();
showPage();
offerVoice();
addEventListener("hashchange", showPage);
addEventListener("pagehide", stop);
speechSynthesis.addEventListener("voiceschanged", offerVoice);
listen.addEventListener("click", () => reading ? stop() : read());
