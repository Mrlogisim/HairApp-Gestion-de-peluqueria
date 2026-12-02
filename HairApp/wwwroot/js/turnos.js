// wwwroot/js/turnos.js
(function () {
    'use strict';

    function escapeHtml(value) {
        if (value === null || value === undefined) return '';
        return String(value)
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    function normalizarTextoBusqueda(txt) {
        if (!txt) return '';
        return String(txt)
            .normalize('NFD')
            .replace(/[\u0300-\u036f]/g, '')
            .toLowerCase()
            .trim();
    }

    function formatMoney(num) {
        const val = Number(num || 0);
        return '$' + val.toLocaleString('es-AR', { minimumFractionDigits: 2, maximumFractionDigits: 2 });
    }

    function formatDateAr(isoDate) {
        if (!isoDate || !/^\d{4}-\d{2}-\d{2}$/.test(isoDate)) return isoDate || '-';
        const [y, m, d] = isoDate.split('-');
        return `${d}/${m}/${y}`;
    }

    function calcularHoraFinLocal(horaIniStr, duracionMin) {
        if (!horaIniStr || !/^\d{2}:\d{2}/.test(horaIniStr) || !duracionMin || duracionMin <= 0) return null;
        const [h, m] = horaIniStr.split(':').map(Number);
        const totalMin = h * 60 + m + duracionMin;
        if (totalMin >= 24 * 60) return null;
        const fh = String(Math.floor(totalMin / 60)).padStart(2, '0');
        const fm = String(totalMin % 60).padStart(2, '0');
        return `${fh}:${fm}`;
    }

    function setupAutoCloseAlerts() {
        document.querySelectorAll('.trn-page .alert:not(#trn-srv-alerta-indisp)').forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    const instance = bootstrap.Alert.getOrCreateInstance(alert);
                    instance.close();
                }
            }, 6000);
        });
    }

    function setupCancelModal() {
        const modal = document.getElementById('modalCancelarTurno');
        if (!modal) return;

        modal.addEventListener('show.bs.modal', (ev) => {
            const btn = ev.relatedTarget;
            if (!btn) return;
            const id = btn.getAttribute('data-turno-id') || '';
            const resumen = btn.getAttribute('data-turno-resumen') || ('Turno #' + id);
            const inputId = document.getElementById('cancelar-turno-id');
            const labelResumen = document.getElementById('cancelar-turno-resumen');
            if (inputId) inputId.value = id;
            if (labelResumen) labelResumen.textContent = resumen;
        });
    }

    // ------------------------------------------------------------------
    // Formulario de Reserva / Modificación de Turno (_TurnoForm.cshtml)
    // ------------------------------------------------------------------
    function setupTurnoForm() {
        const root = document.getElementById('trn-form-root');
        if (!root) return;

        const stateEl = document.getElementById('trn-form-initial-state');
        let initialState = {
            esEdicion: false,
            idTurnoExcluir: null,
            esEspontaneo: false,
            tieneHoraInicioDefinida: false,
            idPromocionSeleccionada: null,
            asignaciones: [],
            peluquerosActivos: [],
            catalogoInicial: null
        };
        if (stateEl && stateEl.textContent) {
            try { initialState = JSON.parse(stateEl.textContent); } catch { }
        }

        const form = document.getElementById('trn-main-form');
        const idClienteHidden = document.getElementById('IdClienteExistente');
        const cliNombreInput = document.getElementById('ClienteNombre');
        const cliApellidoInput = document.getElementById('ClienteApellido');
        const cliTelefonoInput = document.getElementById('ClienteTelefono');
        const cliDniInput = document.getElementById('ClienteDni');
        const clienteSearchInput = document.getElementById('trn-cliente-search');
        const clienteResultsBox = document.getElementById('trn-cliente-resultados');
        const clienteSelectedBanner = document.getElementById('trn-cliente-seleccionado');
        const clienteSelectedTexto = document.getElementById('trn-cliente-sel-texto');
        const btnLimpiarCliente = document.getElementById('trn-btn-limpiar-cliente');
        const tabCliExistente = document.getElementById('trn-cli-tab-existente');
        const tabCliNuevo = document.getElementById('trn-cli-tab-nuevo');
        const panelCliBusqueda = document.getElementById('trn-cli-panel-busqueda');

        const srvSearchInput = document.getElementById('trn-srv-search');
        const srvSearchClearBtn = document.getElementById('trn-srv-search-clear');
        const srvFilterPelSelect = document.getElementById('trn-srv-filter-peluquero');
        const srvFilterDispSelect = document.getElementById('trn-srv-filter-disponibilidad');
        const srvTbody = document.getElementById('trn-srv-tbody');
        const srvEmptyBox = document.getElementById('trn-srv-empty');
        const srvResetFiltrosBtn = document.getElementById('trn-srv-reset-filtros');
        const srvContadorBadge = document.getElementById('trn-srv-contador');
        const srvEstadoGlobal = document.getElementById('trn-srv-estado-global');
        const srvAlertaIndisp = document.getElementById('trn-srv-alerta-indisp');
        const srvAlertaIndispMsg = document.getElementById('trn-srv-alerta-indisp-msg');
        const srvAlertaCloseBtn = document.getElementById('trn-srv-alerta-close');
        const selContainer = document.getElementById('trn-servicios-seleccionados');
        const selCountBadge = document.getElementById('trn-sel-count-badge');

        const fechaInput = document.getElementById('Fecha');
        const horaInicioInput = document.getElementById('HoraInicio');
        const finEstimadoDisplay = document.getElementById('FinEstimadoDisplay');
        const toggleHoraFinBtn = document.getElementById('trn-toggle-hora-fin-manual');
        const horaFinManualWrap = document.getElementById('trn-hora-fin-manual-wrap');
        const horaFinManualInput = document.getElementById('HoraFinManual');
        const confirmarDuracionBox = document.getElementById('trn-confirmar-duracion-box');
        const confirmarDuracionChk = document.getElementById('ConfirmarDuracionMenor');
        const slotsContainer = document.getElementById('trn-slots-disponibles');
        const btnCargarSlots = document.getElementById('trn-btn-cargar-slots');

        const promoSelect = document.getElementById('IdPromocionSeleccionada');
        const promoNotifBox = document.getElementById('trn-promo-notificacion');

        const btnRevisarConfirmar = document.getElementById('trn-btn-revisar-confirmar');
        const btnSubmitConfirmar = document.getElementById('trn-btn-submit-confirmar');
        const modalConfirmarEl = document.getElementById('modalConfirmarTurno');
        const modalProfEl = document.getElementById('modalProfesionalesServicio');

        // Estado reactivo central
        const seleccionadosOrder = [];
        const seleccionadosMap = new Map(); // idServicio -> idPeluquero
        let catalogoData = initialState.catalogoInicial || { horarioEvaluado: false, esReservaFutura: false, servicios: [] };
        let catalogoIndex = new Map();
        let verificandoDisponibilidad = false;
        let ultimaSimulacion = null;
        let promoInicialPendiente = initialState.idPromocionSeleccionada ? Number(initialState.idPromocionSeleccionada) : null;
        let simTimer = null;
        let dispAbortCtrl = null;
        let simAbortCtrl = null;
        let slotsAbortCtrl = null;
        let searchCliTimer = null;
        let envioEnCurso = false;

        (initialState.asignaciones || []).forEach(a => {
            const idSrv = Number(a.idServicio || 0);
            const idPel = Number(a.idPeluquero || 0);
            if (idSrv > 0 && !seleccionadosMap.has(idSrv)) {
                seleccionadosMap.set(idSrv, idPel);
                seleccionadosOrder.push(idSrv);
            }
        });

        function reconstruirIndiceCatalogo() {
            catalogoIndex = new Map();
            (catalogoData?.servicios || []).forEach(s => {
                catalogoIndex.set(Number(s.idServicio), s);
            });
        }
        reconstruirIndiceCatalogo();

        function getAntiForgeryToken() {
            const inp = form ? form.querySelector('input[name="__RequestVerificationToken"]') : null;
            return inp ? inp.value : '';
        }

        function getAsignacionesActuales() {
            return seleccionadosOrder
                .filter(idSrv => seleccionadosMap.has(idSrv))
                .map(idSrv => ({
                    idServicio: idSrv,
                    idPeluquero: seleccionadosMap.get(idSrv) || 0
                }));
        }

        function sincronizarHiddenInputsAsignaciones() {
            const cont = document.getElementById('trn-asignaciones-hidden');
            if (!cont) return;
            const lista = getAsignacionesActuales();
            cont.innerHTML = lista.map((a, idx) => `
                <input type="hidden" name="Asignaciones[${idx}].IdServicio" value="${a.idServicio}" />
                <input type="hidden" name="Asignaciones[${idx}].IdPeluquero" value="${a.idPeluquero}" />
            `).join('');
        }

        function mostrarAlertaIndisponibilidad(mensaje) {
            if (!srvAlertaIndisp || !srvAlertaIndispMsg) return;
            srvAlertaIndispMsg.textContent = mensaje || 'El servicio no está disponible en este momento.';
            srvAlertaIndisp.classList.remove('d-none');
            srvAlertaIndisp.classList.add('d-flex');
            srvAlertaIndisp.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
        }

        function ocultarAlertaIndisponibilidad() {
            if (!srvAlertaIndisp) return;
            srvAlertaIndisp.classList.add('d-none');
            srvAlertaIndisp.classList.remove('d-flex');
        }

        if (srvAlertaCloseBtn) {
            srvAlertaCloseBtn.addEventListener('click', ocultarAlertaIndisponibilidad);
        }

        function obtenerPeluqueroDefaultParaServicio(srv) {
            const pels = srv?.peluqueros || [];
            if (pels.length === 0) return 0;
            const disp = pels.filter(p => p.disponibleEnHorario);
            if (disp.length === 1) return Number(disp[0].idPeluquero);
            if (pels.length === 1 && disp.length > 0) return Number(pels[0].idPeluquero);
            if (disp.length > 0) return Number(disp[0].idPeluquero);
            return Number(pels[0].idPeluquero);
        }

        function agregarServicio(idSrv) {
            const srv = catalogoIndex.get(idSrv);
            if (!srv) return;

            if (srv.estadoDisponibilidad === 'NoDisponible') {
                mostrarAlertaIndisponibilidad(
                    srv.mensajeIndisponibilidad || `El servicio no está disponible: ${srv.nombre} no cumple las condiciones requeridas.`);
                return;
            }

            ocultarAlertaIndisponibilidad();
            if (!seleccionadosMap.has(idSrv)) {
                const pelDefault = obtenerPeluqueroDefaultParaServicio(srv);
                seleccionadosMap.set(idSrv, pelDefault);
                seleccionadosOrder.push(idSrv);
            }

            refrescarUIInmediato();
            consultarDisponibilidadServiciosAsync().then(() => {
                cargarHorariosDisponiblesAsync();
                ejecutarSimulacionAsync();
            });
        }

        function quitarServicio(idSrv) {
            seleccionadosMap.delete(idSrv);
            const idx = seleccionadosOrder.indexOf(idSrv);
            if (idx >= 0) seleccionadosOrder.splice(idx, 1);

            ocultarAlertaIndisponibilidad();
            refrescarUIInmediato();
            consultarDisponibilidadServiciosAsync().then(() => {
                cargarHorariosDisponiblesAsync();
                ejecutarSimulacionAsync();
            });
        }

        function abrirModalProfesionales(idSrv) {
            const srv = catalogoIndex.get(idSrv);
            if (!srv || !modalProfEl) return;

            const subEl = document.getElementById('modal-prof-subtitulo');
            const bodyEl = document.getElementById('modal-prof-body');
            if (subEl) {
                subEl.textContent = `${srv.nombre} · ${srv.duracion} min · ${formatMoney(srv.precio)}`;
            }

            const pels = srv.peluqueros || [];
            if (bodyEl) {
                if (pels.length === 0) {
                    bodyEl.innerHTML = '<div class="trn-notice trn-notice-warn mb-0">No hay peluqueros activos habilitados para realizar este servicio.</div>';
                } else {
                    const horEval = Boolean(catalogoData?.horarioEvaluado);
                    const fechaTxt = formatDateAr(fechaInput?.value || '');
                    const horaTxt = horaInicioInput?.value || '';

                    const headerInfo = horEval
                        ? `<div class="small text-muted mb-2">Disponibilidad evaluada para el <strong>${escapeHtml(fechaTxt)}</strong> a las <strong>${escapeHtml(horaTxt)} hs</strong>:</div>`
                        : `<div class="small text-muted mb-2">Peluqueros habilitados para el <strong>${escapeHtml(fechaTxt)}</strong>. Indicá una hora de inicio para validar ocupación exacta y excepciones:</div>`;

                    const rowsHtml = pels.map(p => {
                        let badgeHtml = '';
                        let motivoHtml = '';
                        if (horEval) {
                            badgeHtml = p.disponibleEnHorario
                                ? '<span class="trn-badge trn-badge-disp-ok"><i class="bi bi-check-circle-fill"></i> Disponible</span>'
                                : '<span class="trn-badge trn-badge-disp-no"><i class="bi bi-x-octagon-fill"></i> No disponible</span>';
                            if (!p.disponibleEnHorario && p.motivoNoDisponible) {
                                motivoHtml = `<div class="small text-danger mt-1">${escapeHtml(p.motivoNoDisponible)}</div>`;
                            }
                        } else {
                            badgeHtml = p.tieneAgendaVigente
                                ? '<span class="trn-badge trn-badge-disp-wait"><i class="bi bi-clock-history"></i> Habilitado · Con agenda</span>'
                                : '<span class="trn-badge trn-badge-disp-no"><i class="bi bi-x-octagon-fill"></i> Sin agenda vigente</span>';
                        }

                        return `
                            <div class="trn-prof-modal-row">
                                <div>
                                    <div class="fw-semibold">${escapeHtml(p.nombreCompleto)}</div>
                                    ${motivoHtml}
                                </div>
                                ${badgeHtml}
                            </div>`;
                    }).join('');

                    bodyEl.innerHTML = headerInfo + rowsHtml;
                }
            }

            if (typeof bootstrap !== 'undefined') {
                bootstrap.Modal.getOrCreateInstance(modalProfEl).show();
            }
        }

        function badgeDisponibilidadHtml(srv) {
            if (verificandoDisponibilidad) {
                return '<span class="trn-badge trn-badge-disp-check"><i class="bi bi-hourglass-split"></i> Verificando</span>';
            }

            if (srv.estadoDisponibilidad === 'Disponible') {
                const estTag = srv.esEstimacionFuturaInsumos
                    ? ' title="Disponibilidad estimada según stock actual y vencimiento previsto para la fecha futura."'
                    : '';
                return `<span class="trn-badge trn-badge-disp-ok"${estTag}><i class="bi bi-check-circle-fill"></i> Disponible</span>`;
            }

            if (srv.estadoDisponibilidad === 'NoDisponible') {
                return `<span class="trn-badge trn-badge-disp-no" title="${escapeHtml(srv.mensajeIndisponibilidad || '')}"><i class="bi bi-x-octagon-fill"></i> No disponible</span>`;
            }

            return '<span class="trn-badge trn-badge-disp-wait"><i class="bi bi-clock-history"></i> Consultar horario</span>';
        }

        function renderizarTablaCatalogo() {
            if (!srvTbody) return;
            const todos = catalogoData?.servicios || [];
            const termNorm = normalizarTextoBusqueda(srvSearchInput?.value || '');
            const filtroPel = srvFilterPelSelect?.value ? Number(srvFilterPelSelect.value) : 0;
            const filtroDisp = srvFilterDispSelect?.value || '';

            if (srvSearchClearBtn) {
                srvSearchClearBtn.classList.toggle('d-none', !srvSearchInput?.value);
            }

            const filtrados = todos.filter(srv => {
                if (termNorm && !normalizarTextoBusqueda(srv.nombre).includes(termNorm))
                    return false;

                if (filtroPel > 0 && !(srv.peluqueros || []).some(p => Number(p.idPeluquero) === filtroPel))
                    return false;

                if (filtroDisp && srv.estadoDisponibilidad !== filtroDisp)
                    return false;

                return true;
            });

            if (srvContadorBadge) {
                srvContadorBadge.textContent = filtrados.length === todos.length
                    ? `${todos.length} servicio(s)`
                    : `${filtrados.length} de ${todos.length} servicio(s)`;
            }

            if (srvEmptyBox) {
                srvEmptyBox.classList.toggle('d-none', filtrados.length > 0 || todos.length === 0);
            }

            srvTbody.innerHTML = filtrados.map(srv => {
                const idSrv = Number(srv.idServicio);
                const yaSel = seleccionadosMap.has(idSrv);
                const pels = srv.peluqueros || [];
                const profTxt = pels.length === 0
                    ? 'Sin peluqueros habilitados'
                    : (pels.length === 1 ? 'Ver 1 peluquero' : `Ver ${pels.length} peluqueros`);
                const noDisp = srv.estadoDisponibilidad === 'NoDisponible';

                let actionBtnHtml;
                if (yaSel) {
                    actionBtnHtml = `
                        <button type="button" class="trn-btn trn-btn-sm trn-btn-ghost-danger trn-btn-quitar-cat" data-servicio-id="${idSrv}">
                            <i class="bi bi-check2"></i> Añadido · Quitar
                        </button>`;
                } else if (noDisp) {
                    actionBtnHtml = `
                        <button type="button" class="trn-btn trn-btn-sm trn-btn-indisp trn-btn-add-cat" data-servicio-id="${idSrv}" title="${escapeHtml(srv.mensajeIndisponibilidad || '')}">
                            <i class="bi bi-plus-lg"></i> Añadir
                        </button>`;
                } else {
                    actionBtnHtml = `
                        <button type="button" class="trn-btn trn-btn-sm trn-btn-primary trn-btn-add-cat" data-servicio-id="${idSrv}">
                            <i class="bi bi-plus-lg"></i> Añadir
                        </button>`;
                }

                return `
                    <tr data-servicio-id="${idSrv}" class="${yaSel ? 'is-selected' : ''}">
                        <td>
                            <strong>${escapeHtml(srv.nombre)}</strong>
                            ${srv.esEstimacionFuturaInsumos ? '<small class="d-block text-muted">Con receta de insumos (estimado)</small>' : ''}
                        </td>
                        <td>${srv.duracion} min</td>
                        <td>${formatMoney(srv.precio)}</td>
                        <td>
                            <button type="button" class="trn-link-prof ${pels.length === 0 ? 'is-none' : ''} trn-btn-ver-prof" data-servicio-id="${idSrv}">
                                <i class="bi bi-people"></i> ${escapeHtml(profTxt)}
                            </button>
                        </td>
                        <td>${badgeDisponibilidadHtml(srv)}</td>
                        <td class="text-end">${actionBtnHtml}</td>
                    </tr>`;
            }).join('');

            srvTbody.querySelectorAll('.trn-btn-ver-prof').forEach(btn => {
                btn.addEventListener('click', () => abrirModalProfesionales(Number(btn.getAttribute('data-servicio-id'))));
            });
            srvTbody.querySelectorAll('.trn-btn-add-cat').forEach(btn => {
                btn.addEventListener('click', () => agregarServicio(Number(btn.getAttribute('data-servicio-id'))));
            });
            srvTbody.querySelectorAll('.trn-btn-quitar-cat').forEach(btn => {
                btn.addEventListener('click', () => quitarServicio(Number(btn.getAttribute('data-servicio-id'))));
            });
        }

        function renderizarServiciosSeleccionados() {
            if (!selContainer) return;
            const lista = getAsignacionesActuales();

            if (selCountBadge) {
                selCountBadge.textContent = `${lista.length} seleccionado(s)`;
            }

            if (lista.length === 0) {
                selContainer.innerHTML = `
                    <div class="trn-empty-selected">
                        Todavía no añadiste servicios al turno. Usá el botón <strong>+ Añadir</strong> del catálogo superior.
                    </div>`;
                return;
            }

            const horEval = Boolean(catalogoData?.horarioEvaluado);

            selContainer.innerHTML = lista.map(asig => {
                const srv = catalogoIndex.get(asig.idServicio);
                if (!srv) return '';

                const pels = srv.peluqueros || [];
                const hasConflict = srv.estadoDisponibilidad === 'NoDisponible';

                let opts = '<option value="">-- Seleccionar peluquero --</option>';
                pels.forEach(p => {
                    const marcaDisp = horEval
                        ? (p.disponibleEnHorario ? ' (Disponible)' : ' (No disponible)')
                        : (p.tieneAgendaVigente ? '' : ' (Sin agenda vigente)');
                    const selectedAttr = Number(asig.idPeluquero) === Number(p.idPeluquero) ? ' selected' : '';
                    opts += `<option value="${p.idPeluquero}"${selectedAttr}>${escapeHtml(p.nombreCompleto)}${marcaDisp}</option>`;
                });

                const pelActualObj = pels.find(p => Number(p.idPeluquero) === Number(asig.idPeluquero));
                let conflictoHtml = '';
                if (hasConflict && srv.mensajeIndisponibilidad) {
                    conflictoHtml = `<div class="small text-danger fw-semibold mt-1"><i class="bi bi-exclamation-triangle-fill me-1"></i>${escapeHtml(srv.mensajeIndisponibilidad)}</div>`;
                } else if (horEval && asig.idPeluquero > 0 && pelActualObj && !pelActualObj.disponibleEnHorario) {
                    conflictoHtml = `<div class="small text-danger fw-semibold mt-1"><i class="bi bi-exclamation-triangle-fill me-1"></i>${escapeHtml(pelActualObj.motivoNoDisponible || 'El peluquero elegido no está disponible en este horario.')}</div>`;
                } else if (asig.idPeluquero <= 0 && pels.length > 0) {
                    conflictoHtml = `<div class="small text-warning fw-semibold mt-1">Seleccioná un peluquero habilitado para este servicio.</div>`;
                }

                return `
                    <div class="trn-sel-row ${hasConflict ? 'has-conflict' : ''}" data-servicio-id="${srv.idServicio}">
                        <div class="row g-2 align-items-center">
                            <div class="col-md-5">
                                <div class="d-flex align-items-center gap-2 flex-wrap">
                                    <strong>${escapeHtml(srv.nombre)}</strong>
                                    ${badgeDisponibilidadHtml(srv)}
                                </div>
                                <div class="trn-caption mt-1">${srv.duracion} min · ${formatMoney(srv.precio)}</div>
                            </div>
                            <div class="col-md-5">
                                <label class="form-label small mb-1" for="pel-sel-${srv.idServicio}">Peluquero asignado</label>
                                <select id="pel-sel-${srv.idServicio}"
                                        class="form-select form-select-sm trn-pel-select"
                                        data-servicio-id="${srv.idServicio}">
                                    ${opts}
                                </select>
                            </div>
                            <div class="col-md-2 text-md-end">
                                <button type="button" class="trn-btn trn-btn-sm trn-btn-ghost-danger trn-btn-quitar-sel" data-servicio-id="${srv.idServicio}">
                                    <i class="bi bi-trash"></i> Quitar
                                </button>
                            </div>
                        </div>
                        ${conflictoHtml}
                    </div>`;
            }).join('');

            selContainer.querySelectorAll('.trn-pel-select').forEach(sel => {
                sel.addEventListener('change', () => {
                    const idSrv = Number(sel.getAttribute('data-servicio-id'));
                    seleccionadosMap.set(idSrv, sel.value ? Number(sel.value) : 0);
                    sincronizarHiddenInputsAsignaciones();
                    actualizarResumenBasicoLocal();
                    consultarDisponibilidadServiciosAsync().then(() => {
                        cargarHorariosDisponiblesAsync();
                        ejecutarSimulacionAsync();
                    });
                });
            });

            selContainer.querySelectorAll('.trn-btn-quitar-sel').forEach(btn => {
                btn.addEventListener('click', () => quitarServicio(Number(btn.getAttribute('data-servicio-id'))));
            });
        }

        function actualizarResumenBasicoLocal() {
            const lista = getAsignacionesActuales();
            let durTotal = 0;
            let subtotal = 0;

            const resumenListaEl = document.getElementById('resumen-servicios-lista');
            const fechaEl = document.getElementById('resumen-fecha');
            const iniEl = document.getElementById('resumen-hora-inicio');
            const finEl = document.getElementById('resumen-hora-fin');
            const durEl = document.getElementById('resumen-duracion');
            const subEl = document.getElementById('resumen-subtotal');

            const itemsHtml = [];
            lista.forEach(a => {
                const srv = catalogoIndex.get(a.idServicio);
                if (!srv) return;
                durTotal += Number(srv.duracion || 0);
                subtotal += Number(srv.precio || 0);
                const pel = (srv.peluqueros || []).find(p => Number(p.idPeluquero) === Number(a.idPeluquero));
                const pelNom = pel ? pel.nombreCompleto : 'Sin peluquero asignado';
                itemsHtml.push(`
                    <div class="trn-resumen-srv-item">
                        <div>
                            <strong>${escapeHtml(srv.nombre)}</strong>
                            <small class="d-block text-muted">${escapeHtml(pelNom)} · ${srv.duracion} min</small>
                        </div>
                        <span class="fw-semibold">${formatMoney(srv.precio)}</span>
                    </div>`);
            });

            if (resumenListaEl) {
                resumenListaEl.innerHTML = itemsHtml.length > 0
                    ? itemsHtml.join('')
                    : '<div class="small text-muted">Sin servicios seleccionados todavía.</div>';
            }

            if (fechaEl) fechaEl.textContent = formatDateAr(fechaInput?.value || '');
            const horaIni = horaInicioInput?.value || '';
            if (iniEl) iniEl.textContent = horaIni || 'Sin definir';
            if (durEl) durEl.textContent = `${durTotal} min`;
            if (subEl) subEl.textContent = formatMoney(subtotal);

            const finAuto = calcularHoraFinLocal(horaIni, durTotal);
            const finEfectiva = (horaFinManualInput && horaFinManualInput.value) ? horaFinManualInput.value : finAuto;

            if (finEstimadoDisplay) {
                if (durTotal > 0 && finEfectiva) {
                    finEstimadoDisplay.value = `${finEfectiva} (${durTotal} min)`;
                } else if (durTotal > 0) {
                    finEstimadoDisplay.value = `Duración: ${durTotal} min`;
                } else {
                    finEstimadoDisplay.value = '-';
                }
            }
            if (finEl) finEl.textContent = finEfectiva || '-';
            if (horaFinManualInput && finAuto) {
                horaFinManualInput.placeholder = finAuto;
            }
        }

        function refrescarUIInmediato() {
            sincronizarHiddenInputsAsignaciones();
            renderizarTablaCatalogo();
            renderizarServiciosSeleccionados();
            actualizarResumenBasicoLocal();
        }

        // ------------------------------------------------------------------
        // Consulta dinámica de disponibilidad al servidor
        // ------------------------------------------------------------------
        async function consultarDisponibilidadServiciosAsync() {
            if (dispAbortCtrl) dispAbortCtrl.abort();
            dispAbortCtrl = new AbortController();

            verificandoDisponibilidad = true;
            if (srvEstadoGlobal) srvEstadoGlobal.textContent = 'Verificando disponibilidad...';
            renderizarTablaCatalogo();

            const payload = {
                fecha: fechaInput?.value || null,
                horaInicio: horaInicioInput?.value || null,
                horaFinManual: horaFinManualInput?.value || null,
                idTurnoExcluir: initialState.idTurnoExcluir,
                esAtencionEspontanea: Boolean(initialState.esEspontaneo),
                asignacionesSeleccionadas: getAsignacionesActuales()
            };

            try {
                const resp = await fetch('/Turnos/ConsultarDisponibilidadServicios', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: JSON.stringify(payload),
                    signal: dispAbortCtrl.signal
                });
                if (!resp.ok) throw new Error();
                const cat = await resp.json();
                catalogoData = cat;
                reconstruirIndiceCatalogo();
                verificandoDisponibilidad = false;

                if (srvEstadoGlobal) {
                    srvEstadoGlobal.textContent = cat.horarioEvaluado
                        ? `Disponibilidad evaluada para ${formatDateAr(fechaInput?.value || '')} ${horaInicioInput?.value || ''}`
                        : 'Definí un horario para validar disponibilidad horaria';
                }

                renderizarTablaCatalogo();
                renderizarServiciosSeleccionados();
                actualizarResumenBasicoLocal();
            } catch (err) {
                if (err?.name === 'AbortError') return;
                verificandoDisponibilidad = false;
                if (srvEstadoGlobal) srvEstadoGlobal.textContent = 'No se pudo actualizar la disponibilidad.';
                renderizarTablaCatalogo();
            }
        }

        // ------------------------------------------------------------------
        // Horarios disponibles sugeridos
        // ------------------------------------------------------------------
        async function cargarHorariosDisponiblesAsync() {
            if (!slotsContainer) return;
            const lista = getAsignacionesActuales().filter(a => a.idServicio > 0 && a.idPeluquero > 0);
            const fecha = fechaInput ? fechaInput.value : '';

            if (!fecha || lista.length === 0) {
                slotsContainer.innerHTML = '<span class="small text-muted">Seleccioná al menos un servicio con peluquero asignado y la fecha para ver horarios disponibles.</span>';
                return;
            }

            if (slotsAbortCtrl) slotsAbortCtrl.abort();
            slotsAbortCtrl = new AbortController();

            slotsContainer.innerHTML = '<span class="small text-muted">Calculando horarios disponibles...</span>';
            try {
                const params = new URLSearchParams({
                    fecha,
                    asignacionesJson: JSON.stringify(lista),
                    espontaneo: String(Boolean(initialState.esEspontaneo))
                });
                if (initialState.idTurnoExcluir) params.append('idTurnoExcluir', String(initialState.idTurnoExcluir));

                const resp = await fetch(`/Turnos/ObtenerHorariosDisponibles?${params.toString()}`, {
                    signal: slotsAbortCtrl.signal
                });
                if (!resp.ok) throw new Error();
                const slots = await resp.json();

                if (!slots || slots.length === 0) {
                    slotsContainer.innerHTML = '<span class="small text-danger fw-semibold">No hay franjas disponibles que cubran la duración completa en la fecha elegida.</span>';
                    return;
                }

                const horaActualVal = horaInicioInput ? horaInicioInput.value : '';
                slotsContainer.innerHTML = slots.map(s => {
                    const active = s.horaInicio === horaActualVal ? 'is-active' : '';
                    return `<button type="button" class="trn-slot-btn ${active}" data-ini="${s.horaInicio}" data-fin="${s.horaFin}">${escapeHtml(s.etiqueta)}</button>`;
                }).join('');

                slotsContainer.querySelectorAll('.trn-slot-btn').forEach(btn => {
                    btn.addEventListener('click', () => {
                        if (horaInicioInput) horaInicioInput.value = btn.getAttribute('data-ini') || '';
                        if (horaFinManualInput) horaFinManualInput.value = '';
                        slotsContainer.querySelectorAll('.trn-slot-btn').forEach(b => b.classList.remove('is-active'));
                        btn.classList.add('is-active');
                        actualizarResumenBasicoLocal();
                        consultarDisponibilidadServiciosAsync().then(() => ejecutarSimulacionAsync());
                    });
                });
            } catch (err) {
                if (err?.name === 'AbortError') return;
                slotsContainer.innerHTML = '<span class="small text-danger">No se pudieron consultar los horarios disponibles.</span>';
            }
        }

        // ------------------------------------------------------------------
        // Simulación completa y notificaciones dinámicas de promociones
        // ------------------------------------------------------------------
        async function ejecutarSimulacionAsync() {
            sincronizarHiddenInputsAsignaciones();
            if (simAbortCtrl) simAbortCtrl.abort();
            simAbortCtrl = new AbortController();

            const lista = getAsignacionesActuales();
            const fecha = fechaInput ? fechaInput.value : '';
            const horaIni = horaInicioInput && horaInicioInput.value ? horaInicioInput.value : null;
            const horaFinMan = horaFinManualInput && horaFinManualInput.value ? horaFinManualInput.value : null;
            const idCli = idClienteHidden && idClienteHidden.value ? Number(idClienteHidden.value) : null;
            const idPromo = promoSelect && promoSelect.value ? Number(promoSelect.value) : promoInicialPendiente;

            const payload = {
                idTurnoExcluir: initialState.idTurnoExcluir,
                esAtencionEspontanea: Boolean(initialState.esEspontaneo),
                fecha: fecha || undefined,
                horaInicio: horaIni,
                horaFinManual: horaFinMan,
                idClienteExistente: idCli,
                idPromocionSeleccionada: idPromo,
                asignaciones: lista
            };

            try {
                const resp = await fetch('/Turnos/SimularReserva', {
                    method: 'POST',
                    headers: {
                        'Content-Type': 'application/json',
                        'RequestVerificationToken': getAntiForgeryToken()
                    },
                    body: JSON.stringify(payload),
                    signal: simAbortCtrl.signal
                });
                if (!resp.ok) return;
                const sim = await resp.json();
                ultimaSimulacion = sim;
                renderizarSimulacion(sim, idPromo);
            } catch (err) {
                if (err?.name === 'AbortError') return;
            }
        }

        function renderizarPromocionNotificacion(sim, promoActualId) {
            if (!promoNotifBox || !promoSelect) return;

            const listaSel = getAsignacionesActuales();
            if (listaSel.length === 0) {
                promoNotifBox.classList.add('d-none');
                promoNotifBox.innerHTML = '';
                return;
            }

            const aplicables = sim.evaluacionPromociones?.promocionesAplicables || [];
            const pendientes = sim.promocionesPendientesCliente || [];

            if (sim.promocionSeleccionadaInvalidada) {
                promoSelect.value = '';
                promoNotifBox.className = 'trn-promo-banner is-invalid mb-3';
                promoNotifBox.innerHTML = `
                    <div class="d-flex align-items-start gap-2">
                        <i class="bi bi-exclamation-triangle-fill mt-1"></i>
                        <div>
                            <strong>Promoción quitada por falta de elegibilidad:</strong>
                            <span>${escapeHtml(sim.motivoPromocionInvalidada || 'La promoción seleccionada dejó de aplicar tras el cambio.')}</span>
                        </div>
                    </div>`;
                return;
            }

            if (aplicables.length > 0 && (!promoActualId || !aplicables.some(p => Number(p.idPromocion) === Number(promoActualId)))) {
                const mejor = aplicables[0];
                const descTexto = mejor.tipoDescuento === 'Porcentual'
                    ? `${mejor.valorDescuento}% OFF (-${formatMoney(mejor.importeDescuento)})`
                    : `${formatMoney(mejor.valorDescuento)} OFF`;

                const textoPrincipal = aplicables.length === 1
                    ? `Los servicios seleccionados permiten aplicar la promoción <strong>${escapeHtml(mejor.nombrePromocion)}</strong> — ${escapeHtml(descTexto)}.`
                    : `Hay <strong>${aplicables.length} promociones disponibles</strong> para esta selección. Podés aplicar <strong>${escapeHtml(mejor.nombrePromocion)}</strong> (${escapeHtml(descTexto)}) o elegir otra abajo.`;

                promoNotifBox.className = 'trn-promo-banner mb-3';
                promoNotifBox.innerHTML = `
                    <div class="d-flex justify-content-between align-items-center gap-2 flex-wrap">
                        <div>
                            <div class="fw-bold"><i class="bi bi-gift-fill me-1"></i>¡Promoción disponible!</div>
                            <div class="small mt-1">${textoPrincipal}</div>
                        </div>
                        <button type="button" id="trn-btn-aplicar-mejor-promo" class="trn-btn trn-btn-sm trn-btn-success" data-promo-id="${mejor.idPromocion}">
                            <i class="bi bi-check2-circle"></i> Aplicar promoción
                        </button>
                    </div>`;

                const btnAplicar = document.getElementById('trn-btn-aplicar-mejor-promo');
                if (btnAplicar) {
                    btnAplicar.addEventListener('click', () => {
                        promoSelect.value = String(mejor.idPromocion);
                        ejecutarSimulacionAsync();
                    });
                }
                return;
            }

            if (pendientes.length > 0 && aplicables.length === 0) {
                const nombres = pendientes.map(p => escapeHtml(p.nombrePromocion)).join(', ');
                promoNotifBox.className = 'trn-promo-banner is-pending mb-3';
                promoNotifBox.innerHTML = `
                    <div class="d-flex align-items-start gap-2">
                        <i class="bi bi-person-badge mt-1"></i>
                        <div>
                            <strong>Promoción personalizada pendiente de verificación:</strong>
                            <span>${nombres}. Identificá al cliente en la sección 3 para confirmar si posee este beneficio disponible.</span>
                        </div>
                    </div>`;
                return;
            }

            if (promoActualId && aplicables.some(p => Number(p.idPromocion) === Number(promoActualId))) {
                const activa = aplicables.find(p => Number(p.idPromocion) === Number(promoActualId));
                promoNotifBox.className = 'trn-promo-banner mb-3';
                promoNotifBox.innerHTML = `
                    <div class="d-flex align-items-center gap-2">
                        <i class="bi bi-check-circle-fill"></i>
                        <span>Promoción aplicada: <strong>${escapeHtml(activa.nombrePromocion)}</strong> (-${formatMoney(activa.importeDescuento)}).</span>
                    </div>`;
                return;
            }

            promoNotifBox.classList.add('d-none');
            promoNotifBox.innerHTML = '';
        }

        function renderizarSimulacion(sim, promoActualId) {
            const durEl = document.getElementById('resumen-duracion');
            const finEl = document.getElementById('resumen-hora-fin');
            const subEl = document.getElementById('resumen-subtotal');
            const descEl = document.getElementById('resumen-descuento');
            const totEl = document.getElementById('resumen-total');
            const alertasBox = document.getElementById('resumen-alertas');
            const recursosBox = document.getElementById('resumen-recursos');

            if (durEl) durEl.textContent = `${sim.duracionTotalMinutos || 0} min`;
            const horaFinTxt = sim.horaFinEfectiva || sim.horaFinCalculada || '-';
            if (finEl) finEl.textContent = horaFinTxt;
            if (finEstimadoDisplay) {
                finEstimadoDisplay.value = (sim.duracionTotalMinutos > 0 && horaFinTxt !== '-')
                    ? `${horaFinTxt} (${sim.duracionTotalMinutos} min)`
                    : (sim.duracionTotalMinutos > 0 ? `Duración: ${sim.duracionTotalMinutos} min` : '-');
            }
            if (subEl) subEl.textContent = formatMoney(sim.subtotal);
            if (descEl) descEl.textContent = `-${formatMoney(sim.descuento)}`;
            if (totEl) totEl.textContent = formatMoney(sim.totalEstimado);

            if (horaFinManualInput && sim.horaFinCalculada) {
                horaFinManualInput.placeholder = sim.horaFinCalculada;
            }

            if (confirmarDuracionBox) {
                if (sim.horaFinMenorQueDuracionCalculada) {
                    confirmarDuracionBox.classList.remove('d-none');
                } else {
                    confirmarDuracionBox.classList.add('d-none');
                    if (confirmarDuracionChk) confirmarDuracionChk.checked = false;
                }
            }

            // Actualizar select de promociones elegibles
            if (promoSelect && sim.evaluacionPromociones) {
                const aplicables = sim.evaluacionPromociones.promocionesAplicables || [];
                const seleccionado = promoActualId ? String(promoActualId) : '';
                const opts = ['<option value="">-- Sin promoción --</option>'];
                aplicables.forEach(p => {
                    const descText = p.tipoDescuento === 'Porcentual'
                        ? `${p.valorDescuento}% OFF (-${formatMoney(p.importeDescuento)})`
                        : `${formatMoney(p.valorDescuento)} OFF`;
                    opts.push(`<option value="${p.idPromocion}">${escapeHtml(p.nombrePromocion)} · ${descText}</option>`);
                });
                promoSelect.innerHTML = opts.join('');
                if (seleccionado && aplicables.some(p => String(p.idPromocion) === seleccionado)) {
                    promoSelect.value = seleccionado;
                } else {
                    promoSelect.value = '';
                }
                promoInicialPendiente = null;
            }

            renderizarPromocionNotificacion(sim, promoSelect ? promoSelect.value : null);

            if (alertasBox) {
                const listaSel = getAsignacionesActuales();
                const tieneHoraIni = Boolean(horaInicioInput?.value);

                if (listaSel.length === 0) {
                    alertasBox.innerHTML = '<div class="trn-notice mb-2"><i class="bi bi-info-circle me-1"></i>Añadí uno o más servicios desde la tabla para iniciar el cálculo de duración, recursos y promociones.</div>';
                } else if (!tieneHoraIni) {
                    const msgsSinHora = [].concat(sim.conflictosInsumos || []);
                    if (msgsSinHora.length > 0) {
                        alertasBox.innerHTML = msgsSinHora.map(m => `<div class="trn-notice trn-notice-warn mb-2"><i class="bi bi-exclamation-triangle me-1"></i>${escapeHtml(m)}</div>`).join('');
                    } else {
                        alertasBox.innerHTML = '<div class="trn-notice mb-2"><i class="bi bi-clock me-1"></i>Elegí un horario de inicio o pulsá un horario sugerido para completar la validación.</div>';
                    }
                } else {
                    const conflictosCriticos = []
                        .concat(sim.mensajesDisponibilidad || [])
                        .concat(sim.conflictosEquipamiento || []);

                    if (initialState.esEspontaneo && (sim.conflictosInsumos || []).length > 0) {
                        conflictosCriticos.push(...sim.conflictosInsumos);
                    }

                    if (conflictosCriticos.length > 0) {
                        alertasBox.innerHTML = conflictosCriticos.map(m => `<div class="trn-notice trn-notice-danger mb-2"><i class="bi bi-exclamation-octagon me-1"></i>${escapeHtml(m)}</div>`).join('');
                    } else if (sim.valido) {
                        let htmlOk = '<div class="alert alert-success py-2 px-3 small mb-2"><i class="bi bi-check-circle me-1"></i>Disponibilidad de peluqueros y equipamiento verificada para el horario elegido.</div>';
                        if (!initialState.esEspontaneo && (sim.conflictosInsumos || []).length > 0) {
                            htmlOk += sim.conflictosInsumos.map(m => `<div class="trn-notice trn-notice-warn mb-2"><i class="bi bi-exclamation-triangle me-1"></i>${escapeHtml(m)} (verificado contra stock actual; para reserva futura requiere reposición antes de atender).</div>`).join('');
                        }
                        alertasBox.innerHTML = htmlOk;
                    } else {
                        alertasBox.innerHTML = '';
                    }
                }
            }

            if (recursosBox) {
                const htmlPartes = [];
                (sim.equipamientosRequeridos || []).forEach(eq => {
                    htmlPartes.push(`<div class="small text-muted"><i class="bi bi-tools me-1"></i>Equipo: <strong>${escapeHtml(eq.nombre)}</strong> (req. ${eq.cantidadRequerida} / disp. ${eq.cantidadTotalInventario})</div>`);
                });
                (sim.insumosRequeridos || []).forEach(ins => {
                    const msg = ins.sinRecetaDefinida
                        ? 'sin cantidad estimada'
                        : `${ins.cantidadRequerida} ${ins.unidadMedida} (vigente: ${ins.stockDisponible}${ins.stockVencido > 0 ? `, vencido excl.: ${ins.stockVencido}` : ''})`;
                    htmlPartes.push(`<div class="small ${ins.stockSuficiente ? 'text-muted' : 'text-danger fw-semibold'}"><i class="bi bi-droplet me-1"></i>Insumo: <strong>${escapeHtml(ins.nombreTipoInsumo)}</strong> (${escapeHtml(msg)})</div>`);
                });
                recursosBox.innerHTML = htmlPartes.join('');
            }
        }

        function programarSimulacion() {
            clearTimeout(simTimer);
            simTimer = setTimeout(() => ejecutarSimulacionAsync(), 180);
        }

        // ------------------------------------------------------------------
        // Información del cliente (Existente vs Nuevo presencial)
        // ------------------------------------------------------------------
        function setModoCliente(esNuevo) {
            if (tabCliExistente) tabCliExistente.classList.toggle('is-active', !esNuevo);
            if (tabCliNuevo) tabCliNuevo.classList.toggle('is-active', esNuevo);
            if (panelCliBusqueda) panelCliBusqueda.classList.toggle('d-none', esNuevo);

            if (esNuevo) {
                if (idClienteHidden) idClienteHidden.value = '';
                if (clienteSelectedBanner) clienteSelectedBanner.classList.add('d-none');
                if (clienteResultsBox) clienteResultsBox.innerHTML = '';
                programarSimulacion();
            }
        }

        if (tabCliExistente) tabCliExistente.addEventListener('click', () => setModoCliente(false));
        if (tabCliNuevo) tabCliNuevo.addEventListener('click', () => setModoCliente(true));

        async function buscarClientesAsync(term) {
            if (!clienteResultsBox) return;
            try {
                const resp = await fetch(`/Turnos/BuscarClientes?term=${encodeURIComponent(term || '')}`);
                if (!resp.ok) return;
                const lista = await resp.json();
                if (!lista || lista.length === 0) {
                    clienteResultsBox.innerHTML = '<div class="small text-muted p-2 border rounded bg-light">Sin coincidencias. Podés registrarlo abajo como nuevo cliente presencial sin cuenta web.</div>';
                    return;
                }

                clienteResultsBox.innerHTML = lista.map(c => {
                    const docInfo = [
                        c.dni ? `DNI ${escapeHtml(c.dni)}` : null,
                        c.telefono ? `Tel: ${escapeHtml(c.telefono)}` : null,
                        c.tieneCuentaWeb ? 'Con cuenta web' : 'Sin cuenta web'
                    ].filter(Boolean).join(' · ');

                    return `
                        <button type="button" class="list-group-item list-group-item-action py-2 px-3 trn-cliente-opt"
                                data-id="${c.idCliente}"
                                data-nombre="${escapeHtml(c.nombre)}"
                                data-apellido="${escapeHtml(c.apellido)}"
                                data-dni="${escapeHtml(c.dni || '')}"
                                data-tel="${escapeHtml(c.telefono || '')}">
                            <div class="d-flex justify-content-between align-items-center">
                                <strong>${escapeHtml(c.nombreCompleto)}</strong>
                                <span class="badge ${c.tieneCuentaWeb ? 'bg-primary' : 'bg-secondary'}">${c.tieneCuentaWeb ? 'Usuario web' : 'Presencial'}</span>
                            </div>
                            <small class="text-muted">${docInfo}</small>
                        </button>`;
                }).join('');

                clienteResultsBox.querySelectorAll('.trn-cliente-opt').forEach(btn => {
                    btn.addEventListener('click', () => {
                        const id = btn.getAttribute('data-id');
                        if (idClienteHidden) idClienteHidden.value = id;
                        if (cliNombreInput) cliNombreInput.value = btn.getAttribute('data-nombre') || '';
                        if (cliApellidoInput) cliApellidoInput.value = btn.getAttribute('data-apellido') || '';
                        if (cliDniInput) cliDniInput.value = btn.getAttribute('data-dni') || '';
                        if (cliTelefonoInput) cliTelefonoInput.value = btn.getAttribute('data-tel') || '';

                        if (clienteSelectedTexto) {
                            clienteSelectedTexto.textContent = `${cliNombreInput?.value || ''} ${cliApellidoInput?.value || ''} (Cliente #${id})`;
                        }
                        if (clienteSelectedBanner) clienteSelectedBanner.classList.remove('d-none');
                        clienteResultsBox.innerHTML = '';
                        programarSimulacion();
                    });
                });
            } catch {
            }
        }

        if (clienteSearchInput) {
            clienteSearchInput.addEventListener('input', () => {
                clearTimeout(searchCliTimer);
                searchCliTimer = setTimeout(() => buscarClientesAsync(clienteSearchInput.value), 250);
            });
        }

        if (btnLimpiarCliente) {
            btnLimpiarCliente.addEventListener('click', () => {
                if (idClienteHidden) idClienteHidden.value = '';
                if (clienteSelectedBanner) clienteSelectedBanner.classList.add('d-none');
                if (cliNombreInput) cliNombreInput.value = '';
                if (cliApellidoInput) cliApellidoInput.value = '';
                if (cliDniInput) cliDniInput.value = '';
                if (cliTelefonoInput) cliTelefonoInput.value = '';
                setModoCliente(true);
            });
        }

        // ------------------------------------------------------------------
        // Eventos de buscador/filtros, fecha/hora y modal de confirmación
        // ------------------------------------------------------------------
        if (srvSearchInput) srvSearchInput.addEventListener('input', renderizarTablaCatalogo);
        if (srvFilterPelSelect) srvFilterPelSelect.addEventListener('change', renderizarTablaCatalogo);
        if (srvFilterDispSelect) srvFilterDispSelect.addEventListener('change', renderizarTablaCatalogo);

        if (srvSearchClearBtn) {
            srvSearchClearBtn.addEventListener('click', () => {
                if (srvSearchInput) srvSearchInput.value = '';
                renderizarTablaCatalogo();
            });
        }

        if (srvResetFiltrosBtn) {
            srvResetFiltrosBtn.addEventListener('click', () => {
                if (srvSearchInput) srvSearchInput.value = '';
                if (srvFilterPelSelect) srvFilterPelSelect.value = '';
                if (srvFilterDispSelect) srvFilterDispSelect.value = '';
                renderizarTablaCatalogo();
            });
        }

        if (toggleHoraFinBtn && horaFinManualWrap) {
            toggleHoraFinBtn.addEventListener('click', () => {
                const oculto = horaFinManualWrap.classList.contains('d-none');
                if (oculto) {
                    horaFinManualWrap.classList.remove('d-none');
                    toggleHoraFinBtn.innerHTML = '<i class="bi bi-sliders2 me-1"></i>Ocultar ajuste manual y usar fin automático';
                    toggleHoraFinBtn.setAttribute('aria-expanded', 'true');
                } else {
                    horaFinManualWrap.classList.add('d-none');
                    if (horaFinManualInput) horaFinManualInput.value = '';
                    if (confirmarDuracionChk) confirmarDuracionChk.checked = false;
                    toggleHoraFinBtn.innerHTML = '<i class="bi bi-sliders2 me-1"></i>Ajustar hora de fin manualmente (avanzado)';
                    toggleHoraFinBtn.setAttribute('aria-expanded', 'false');
                    actualizarResumenBasicoLocal();
                    consultarDisponibilidadServiciosAsync().then(() => ejecutarSimulacionAsync());
                }
            });
        }

        [fechaInput, horaInicioInput, horaFinManualInput, promoSelect].forEach(el => {
            if (!el) return;
            el.addEventListener('change', () => {
                actualizarResumenBasicoLocal();
                if (el === fechaInput || el === horaInicioInput || el === horaFinManualInput) {
                    consultarDisponibilidadServiciosAsync().then(() => {
                        if (el === fechaInput) cargarHorariosDisponiblesAsync();
                        ejecutarSimulacionAsync();
                    });
                } else {
                    ejecutarSimulacionAsync();
                }
            });
        });

        if (btnCargarSlots) {
            btnCargarSlots.addEventListener('click', () => cargarHorariosDisponiblesAsync());
        }

        if (btnRevisarConfirmar && modalConfirmarEl && form) {
            btnRevisarConfirmar.addEventListener('click', async () => {
                sincronizarHiddenInputsAsignaciones();
                const lista = getAsignacionesActuales();

                if (lista.length === 0) {
                    mostrarAlertaIndisponibilidad('Debe añadir al menos un servicio antes de revisar y confirmar la reserva.');
                    return;
                }

                if (lista.some(a => a.idPeluquero <= 0)) {
                    mostrarAlertaIndisponibilidad('Todos los servicios seleccionados deben tener un peluquero habilitado asignado.');
                    return;
                }

                if (!form.reportValidity()) {
                    return;
                }

                await ejecutarSimulacionAsync();

                if (ultimaSimulacion) {
                    const bloqueos = []
                        .concat(ultimaSimulacion.mensajesDisponibilidad || [])
                        .concat(ultimaSimulacion.conflictosEquipamiento || []);

                    if (initialState.esEspontaneo && (ultimaSimulacion.conflictosInsumos || []).length > 0) {
                        bloqueos.push(...ultimaSimulacion.conflictosInsumos);
                    }

                    if (ultimaSimulacion.horaFinMenorQueDuracionCalculada && (!confirmarDuracionChk || !confirmarDuracionChk.checked)) {
                        if (confirmarDuracionBox) {
                            confirmarDuracionBox.classList.remove('d-none');
                            confirmarDuracionBox.scrollIntoView({ behavior: 'smooth', block: 'center' });
                        }
                        return;
                    }

                    if (!ultimaSimulacion.valido || bloqueos.length > 0) {
                        document.getElementById('resumen-alertas')?.scrollIntoView({ behavior: 'smooth', block: 'center' });
                        return;
                    }
                }

                const resumenBody = document.getElementById('modal-confirmar-resumen');
                const notaStockEl = document.getElementById('modal-confirmar-nota-stock');
                if (resumenBody) {
                    const cliTxt = `${cliNombreInput?.value || ''} ${cliApellidoInput?.value || ''}`.trim() || 'Sin especificar';
                    const fechaTxt = formatDateAr(fechaInput?.value || '-');
                    const iniTxt = horaInicioInput?.value || '-';
                    const finTxt = ultimaSimulacion?.horaFinEfectiva || horaFinManualInput?.value || '-';
                    const durTxt = ultimaSimulacion ? `${ultimaSimulacion.duracionTotalMinutos} min` : '-';
                    const subTxt = ultimaSimulacion ? formatMoney(ultimaSimulacion.subtotal) : formatMoney(0);
                    const descTxt = ultimaSimulacion ? formatMoney(ultimaSimulacion.descuento) : formatMoney(0);
                    const totalTxt = ultimaSimulacion ? formatMoney(ultimaSimulacion.totalEstimado) : formatMoney(0);

                    const serviciosTxt = lista.map(a => {
                        const srv = catalogoIndex.get(a.idServicio);
                        const pel = srv?.peluqueros?.find(p => Number(p.idPeluquero) === Number(a.idPeluquero));
                        const nomSrv = srv?.nombre || `Servicio #${a.idServicio}`;
                        const nomPel = pel?.nombreCompleto || `Peluquero #${a.idPeluquero}`;
                        return `<li><strong>${escapeHtml(nomSrv)}</strong> (${srv?.duracion || 0} min) — ${escapeHtml(nomPel)}</li>`;
                    }).join('');

                    resumenBody.innerHTML = `
                        <p class="mb-2"><strong>Modalidad:</strong> ${initialState.esEspontaneo ? 'Atención espontánea (En proceso)' : 'Reserva anticipada'}</p>
                        <p class="mb-2"><strong>Cliente:</strong> ${escapeHtml(cliTxt)}</p>
                        <p class="mb-2"><strong>Fecha y horario:</strong> ${escapeHtml(fechaTxt)} de ${escapeHtml(iniTxt)} a ${escapeHtml(finTxt)} (${escapeHtml(durTxt)})</p>
                        <p class="mb-1"><strong>Servicios y peluqueros:</strong></p>
                        <ul class="mb-2">${serviciosTxt}</ul>
                        <p class="mb-1"><strong>Subtotal:</strong> ${subTxt} · <strong>Descuento:</strong> -${descTxt}</p>
                        <p class="mb-0"><strong>Total estimado:</strong> <span class="fs-5 fw-bold text-primary">${totalTxt}</span></p>
                    `;
                }

                if (notaStockEl && !initialState.esEspontaneo && ultimaSimulacion?.conflictosInsumos?.length > 0) {
                    notaStockEl.className = 'trn-notice trn-notice-warn mt-3 mb-0';
                    notaStockEl.textContent = 'Atención: algunos insumos presentan faltante o vencimiento frente al stock actual; deberá existir stock vigente al momento de atender y finalizar el turno.';
                }

                if (typeof bootstrap !== 'undefined') {
                    bootstrap.Modal.getOrCreateInstance(modalConfirmarEl).show();
                }
            });
        }

        if (form) {
            form.addEventListener('submit', (ev) => {
                if (envioEnCurso) {
                    ev.preventDefault();
                    return;
                }
                sincronizarHiddenInputsAsignaciones();
                envioEnCurso = true;
                if (btnSubmitConfirmar) {
                    btnSubmitConfirmar.disabled = true;
                    btnSubmitConfirmar.innerHTML = '<span class="spinner-border spinner-border-sm me-1"></span>Guardando...';
                }
            });
        }

        // Inicialización inmediata con CatalogoInicial embebido
        refrescarUIInmediato();
        cargarHorariosDisponiblesAsync();
        ejecutarSimulacionAsync();
    }

    // ------------------------------------------------------------------
    // Registrar / Finalización de Turno (Registrar.cshtml)
    // ------------------------------------------------------------------
    function setupRegistrarPage() {
        const root = document.getElementById('trn-registrar-root');
        if (!root) return;

        const fechaPrev = root.getAttribute('data-fecha-prevista') || '';
        const horaPrev = root.getAttribute('data-hora-fin-prevista') || '';
        const fechaRealInp = document.getElementById('FechaFinReal');
        const horaRealInp = document.getElementById('HoraFinReal');
        const tardanzaBadge = document.getElementById('reg-estado-tardanza-preview');
        const promoSel = document.getElementById('IdPromocionAplicar');
        const subtotal = Number(root.getAttribute('data-subtotal') || 0);
        const senaInp = document.getElementById('Sena');
        const descEl = document.getElementById('reg-resumen-descuento');
        const totEl = document.getElementById('reg-resumen-total');
        const saldoEl = document.getElementById('reg-resumen-saldo');

        function actualizarTardanza() {
            if (!fechaPrev || !horaPrev || !fechaRealInp || !horaRealInp || !tardanzaBadge) return;
            const prev = new Date(`${fechaPrev}T${horaPrev}:00`);
            const real = new Date(`${fechaRealInp.value}T${horaRealInp.value}:00`);
            if (isNaN(prev.getTime()) || isNaN(real.getTime())) return;

            const diffMin = Math.round((real.getTime() - prev.getTime()) / 60000);
            if (diffMin > 5) {
                tardanzaBadge.className = 'trn-badge trn-badge-tardanza';
                tardanzaBadge.innerHTML = `<span class="trn-dot"></span>Concluido con tardanza (+${diffMin} min respecto de ${horaPrev})`;
            } else {
                tardanzaBadge.className = 'trn-badge trn-badge-concluido';
                tardanzaBadge.innerHTML = `<span class="trn-dot"></span>Concluido en término (tolerancia máx. 5 min)`;
            }
        }

        function actualizarTotales() {
            let descuento = 0;
            if (promoSel && promoSel.selectedIndex >= 0) {
                const opt = promoSel.options[promoSel.selectedIndex];
                descuento = Number(opt.getAttribute('data-descuento') || 0);
            }
            const total = Math.max(0, subtotal - descuento);
            const sena = senaInp ? Math.max(0, Number(senaInp.value || 0)) : 0;
            const saldo = Math.max(0, total - sena);

            if (descEl) descEl.textContent = `-${formatMoney(descuento)}`;
            if (totEl) totEl.textContent = formatMoney(total);
            if (saldoEl) saldoEl.textContent = formatMoney(saldo);
        }

        [fechaRealInp, horaRealInp].forEach(el => {
            if (el) el.addEventListener('change', actualizarTardanza);
        });
        if (promoSel) promoSel.addEventListener('change', actualizarTotales);
        if (senaInp) senaInp.addEventListener('input', actualizarTotales);

        actualizarTardanza();
        actualizarTotales();
    }

    document.addEventListener('DOMContentLoaded', function () {
        setupAutoCloseAlerts();
        setupCancelModal();
        setupTurnoForm();
        setupRegistrarPage();
    });
})();
