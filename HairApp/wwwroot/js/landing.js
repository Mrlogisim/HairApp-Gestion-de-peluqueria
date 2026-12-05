(function () {
    'use strict';

    function setupNavbarScrollAndCollapse() {
        var menuEl = document.getElementById('lndNavbarMenu');
        var navLinks = document.querySelectorAll('.lnd-nav-links .nav-link');

        navLinks.forEach(function (link) {
            link.addEventListener('click', function () {
                if (menuEl && menuEl.classList.contains('show') && window.bootstrap) {
                    var collapse = window.bootstrap.Collapse.getOrCreateInstance(menuEl);
                    collapse.hide();
                }
            });
        });

        var sections = Array.from(document.querySelectorAll('main section[id]'));
        if (sections.length === 0 || navLinks.length === 0) {
            return;
        }

        function updateActiveLink() {
            var scrollPos = window.scrollY + 120;
            var activeId = sections[0].id;

            for (var i = 0; i < sections.length; i++) {
                if (sections[i].offsetTop <= scrollPos) {
                    activeId = sections[i].id;
                }
            }

            navLinks.forEach(function (link) {
                var target = link.getAttribute('href') || '';
                link.classList.toggle('is-active', target === '#' + activeId);
            });
        }

        window.addEventListener('scroll', updateActiveLink, { passive: true });
        updateActiveLink();
    }

    function setupServiceDetailModal() {
        var nombreEl = document.getElementById('lnd-mdl-srv-nombre');
        var descEl = document.getElementById('lnd-mdl-srv-desc');
        var precioEl = document.getElementById('lnd-mdl-srv-precio');
        var duracionEl = document.getElementById('lnd-mdl-srv-duracion');

        if (!nombreEl || !descEl || !precioEl || !duracionEl) {
            return;
        }

        document.addEventListener('click', function (ev) {
            var btn = ev.target && ev.target.closest ? ev.target.closest('.js-lnd-service-info') : null;
            if (!btn) {
                return;
            }

            nombreEl.textContent = btn.getAttribute('data-nombre') || '';
            descEl.textContent = btn.getAttribute('data-descripcion') || '';
            precioEl.textContent = btn.getAttribute('data-precio') || '';
            duracionEl.textContent = btn.getAttribute('data-duracion') || '';
        });
    }

    function setupRevealObserver() {
        if (!('IntersectionObserver' in window) ||
            (window.matchMedia && window.matchMedia('(prefers-reduced-motion: reduce)').matches)) {
            return;
        }

        var cards = document.querySelectorAll('.lnd-card, .lnd-step-card, .lnd-benefit-card');
        if (cards.length === 0) {
            return;
        }

        var observer = new IntersectionObserver(function (entries) {
            entries.forEach(function (entry) {
                if (entry.isIntersecting) {
                    entry.target.classList.add('is-visible');
                    observer.unobserve(entry.target);
                }
            });
        }, { threshold: 0.08 });

        cards.forEach(function (card) {
            card.classList.add('lnd-reveal');
            observer.observe(card);
        });
    }

    document.addEventListener('DOMContentLoaded', function () {
        setupNavbarScrollAndCollapse();
        setupServiceDetailModal();
        setupRevealObserver();
    });
})();
