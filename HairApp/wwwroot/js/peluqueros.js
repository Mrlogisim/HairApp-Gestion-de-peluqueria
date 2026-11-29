// wwwroot/js/peluqueros.js
class PeluquerosManager {
    constructor() {
        this.agendasData = this.cargarAgendasJson();
        this.init();
    }

    cargarAgendasJson() {
        const el = document.getElementById('pel-agendas-data');
        if (!el) return [];
        try {
            const parsed = JSON.parse(el.textContent || '[]');
            return Array.isArray(parsed) ? parsed : [];
        } catch (err) {
            console.error('No se pudo parsear #pel-agendas-data:', err);
            return [];
        }
    }

    escapeHtml(val) {
        return String(val ?? '')
            .replaceAll('&', '&amp;')
            .replaceAll('<', '&lt;')
            .replaceAll('>', '&gt;')
            .replaceAll('"', '&quot;')
            .replaceAll("'", '&#39;');
    }

    formatDate(isoDate) {
        if (!isoDate) return 'Sin fecha final';
        const parts = String(isoDate).slice(0, 10).split('-');
        if (parts.length !== 3) return isoDate;
        return `${parts[2]}/${parts[1]}/${parts[0]}`;
    }

    formatDateTime(isoLocal) {
        if (!isoLocal) return '';
        const str = String(isoLocal);
        const datePart = this.formatDate(str.slice(0, 10));
        const timePart = str.length >= 16 ? str.slice(11, 16) : '';
        return timePart ? `${datePart} ${timePart}` : datePart;
    }

    badgeClassPorSituacion(situacion) {
        switch (situacion) {
            case 'Vigente': return 'pel-badge-success';
            case 'Programada': return 'pel-badge-info';
            case 'Finalizada': return 'pel-badge-muted';
            default: return 'pel-badge-muted';
        }
    }

    getAgenda(idAgenda) {
        const id = Number(idAgenda);
        return this.agendasData.find(a => Number(a.idAgenda) === id) || null;
    }

    init() {
        this.setupModalBaja();
        this.setupTabsDetails();
        this.setupAgendaPickers();
        this.setupModalVerAgenda();
        this.setupModalEliminarAgenda();
        this.setupModalesExcepciones();
        this.setupValidacionesUnicidad();
        this.setupFiltrosServicios();
        this.setupTablasHorarios();
        this.setupTablasExcepcionesIniciales();
        this.setupAgendaFormulario();
        this.setupFotoPreview();
        this.setupAutoCloseAlerts();
    }

    setupAutoCloseAlerts() {
        document.querySelectorAll('.alert-dismissible').forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    bootstrap.Alert.getOrCreateInstance(alert).close();
                }
            }, 6500);
        });
    }

    setupFotoPreview() {
        document.querySelectorAll('input[type="file"][name="fotoArchivo"]').forEach(input => {
            input.addEventListener('change', () => {
                const previewSel = input.getAttribute('data-preview-target');
                const preview = previewSel ? document.querySelector(previewSel) : null;
                if (!preview || !input.files || input.files.length === 0) return;

                const file = input.files[0];
                if (!file.type.startsWith('image/')) return;
                const reader = new FileReader();
                reader.onload = (e) => {
                    if (e.target?.result) {
                        preview.innerHTML = `<img src="${e.target.result}" alt="Vista previa" class="pel-photo-preview" />`;
                    }
                };
                reader.readAsDataURL(file);
            });
        });
    }

    setupModalBaja() {
        const modal = document.getElementById('modalBaja');
        if (!modal) return;
        modal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const idEl = document.getElementById('baja-id');
            const nomEl = document.getElementById('baja-nombre');
            if (idEl) idEl.value = btn.getAttribute('data-id') || '';
            if (nomEl) nomEl.textContent = btn.getAttribute('data-nombre') || '';
        });
    }

    activarTabDetails(tabId) {
        const botones = document.querySelectorAll('[data-pel-tab]');
        const paneles = document.querySelectorAll('[data-pel-panel]');
        if (!botones.length || !paneles.length) return;

        let encontrado = false;
        botones.forEach(btn => {
            const activo = btn.getAttribute('data-pel-tab') === tabId;
            if (activo) encontrado = true;
            btn.classList.toggle('active', activo);
            btn.setAttribute('aria-selected', activo ? 'true' : 'false');
        });

        if (!encontrado) {
            tabId = botones[0].getAttribute('data-pel-tab') || 'info';
            botones[0].classList.add('active');
            botones[0].setAttribute('aria-selected', 'true');
        }

        paneles.forEach(panel => {
            const activo = panel.getAttribute('data-pel-panel') === tabId;
            panel.classList.toggle('d-none', !activo);
        });

        try {
            const url = new URL(window.location.href);
            url.searchParams.set('tab', tabId);
            window.history.replaceState({}, '', url.toString());
        } catch {
            // Ignorar si el navegador restringe history
        }
    }

    setupTabsDetails() {
        const container = document.getElementById('pel-details-root');
        if (!container) return;

        document.addEventListener('click', (ev) => {
            const tabTrigger = ev.target.closest('[data-pel-tab], [data-pel-tab-jump]');
            if (!tabTrigger) return;
            const targetTab = tabTrigger.getAttribute('data-pel-tab') || tabTrigger.getAttribute('data-pel-tab-jump');
            if (!targetTab) return;
            ev.preventDefault();

            const targetAgendaId = tabTrigger.getAttribute('data-agenda-id');
            if (targetAgendaId) {
                this.seleccionarAgendaEnPickers(Number(targetAgendaId));
            }
            this.activarTabDetails(targetTab);
        });

        const initialTab = container.getAttribute('data-initial-tab') || 'info';
        this.activarTabDetails(initialTab);
    }

    seleccionarAgendaEnPickers(idAgenda) {
        if (!idAgenda) return;
        document.querySelectorAll('[data-pel-agenda-picker="true"]').forEach(sel => {
            if (Array.from(sel.options).some(o => Number(o.value) === Number(idAgenda))) {
                sel.value = String(idAgenda);
            }
        });
        this.renderHorariosAgenda(idAgenda);
        this.renderExcepcionesAgenda(idAgenda);

        try {
            const url = new URL(window.location.href);
            url.searchParams.set('agendaId', String(idAgenda));
            window.history.replaceState({}, '', url.toString());
        } catch {
            // Ignorar
        }
    }

    setupAgendaPickers() {
        const pickers = document.querySelectorAll('[data-pel-agenda-picker="true"]');
        if (!pickers.length) return;

        pickers.forEach(picker => {
            picker.addEventListener('change', () => {
                const idSel = Number(picker.value);
                this.seleccionarAgendaEnPickers(idSel);
            });
        });

        const initialId = Number(pickers[0].value || 0);
        if (initialId > 0) {
            this.renderHorariosAgenda(initialId);
            this.renderExcepcionesAgenda(initialId);
        }
    }

    renderHorariosAgenda(idAgenda) {
        const grid = document.getElementById('pel-horarios-daycards');
        if (!grid) return;

        const agenda = this.getAgenda(idAgenda);
        if (!agenda) {
            grid.innerHTML = '';
            return;
        }

        const weekdays = ['Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado', 'Domingo'];
        const horarios = Array.isArray(agenda.horarios) ? agenda.horarios : [];

        grid.innerHTML = weekdays.map((dayName, idx) => {
            const diaNum = idx + 1;
            const franjas = horarios.filter(h => Number(h.diaSemana) === diaNum);
            const esNoLaborable = franjas.length === 0;
            const contenido = esNoLaborable
                ? '<span class="pel-day-empty">No laborable</span>'
                : franjas.map(f =>
                    `<div class="pel-time-slot">${this.escapeHtml(f.horaInicio)} – ${this.escapeHtml(f.horaFin)}<small>${this.escapeHtml(f.tipoTurno)}</small></div>`
                ).join('');

            return `<div class="pel-day ${esNoLaborable ? 'pel-none' : ''}"><h4>${dayName}</h4>${contenido}</div>`;
        }).join('');

        const metaEl = document.getElementById('pel-horarios-agenda-meta');
        if (metaEl) {
            const cls = this.badgeClassPorSituacion(agenda.situacionTemporal);
            metaEl.innerHTML = `<span class="pel-badge ${cls}"><span class="pel-dot"></span>${this.escapeHtml(agenda.situacionTemporal)}</span>
                <span class="pel-caption">Estado almacenado: <strong>${this.escapeHtml(agenda.estado)}</strong> · Vigencia: ${this.formatDate(agenda.fechaDesde)} — ${this.formatDate(agenda.fechaHasta)}</span>`;
        }

        const btnEditar = document.getElementById('pel-btn-editar-horarios-agenda');
        if (btnEditar) {
            btnEditar.setAttribute('href', `/Peluqueros/EditarAgenda/${agenda.idAgenda}`);
            btnEditar.innerHTML = `<i class="bi bi-pencil-square me-1"></i>Editar horarios de Agenda #${agenda.idAgenda}`;
        }
    }

    renderExcepcionesAgenda(idAgenda) {
        const container = document.getElementById('pel-excepciones-listado');
        if (!container) return;

        const agenda = this.getAgenda(idAgenda);
        if (!agenda) return;

        const titleEl = document.getElementById('pel-excepciones-card-title');
        if (titleEl) {
            titleEl.textContent = `Excepciones · Agenda #${agenda.idAgenda} (${this.formatDate(agenda.fechaDesde)} — ${this.formatDate(agenda.fechaHasta)})`;
        }

        const btnNuevaExc = document.getElementById('pel-btn-nueva-excepcion');
        const avisoInactiva = document.getElementById('pel-excepciones-agenda-inactiva');
        const esActiva = agenda.estado === 'Activo';
        if (btnNuevaExc) {
            btnNuevaExc.disabled = !esActiva;
            btnNuevaExc.setAttribute('data-agenda-id', String(agenda.idAgenda));
            btnNuevaExc.setAttribute('data-agenda-desde', agenda.fechaDesde || '');
            btnNuevaExc.setAttribute('data-agenda-hasta', agenda.fechaHasta || '');
            btnNuevaExc.title = esActiva ? '' : 'No se pueden registrar excepciones en una agenda inactiva.';
        }
        if (avisoInactiva) {
            avisoInactiva.classList.toggle('d-none', esActiva);
        }

        const excepciones = Array.isArray(agenda.excepciones) ? agenda.excepciones : [];
        if (excepciones.length === 0) {
            container.innerHTML = '<div class="pel-empty"><i class="bi bi-calendar-check d-block fs-3 mb-2 text-muted"></i>No hay excepciones horarias registradas para esta agenda.</div>';
            return;
        }

        const esSoloLectura = container.getAttribute('data-readonly') === 'true';
        const peluqueroId = container.getAttribute('data-peluquero-id') || '0';

        container.innerHTML = excepciones.map(ex => {
            const acciones = esSoloLectura
                ? '<span class="pel-badge pel-badge-warning"><span class="pel-dot"></span>Bloqueo</span>'
                : `<div class="d-flex align-items-center gap-2 flex-wrap">
                        <span class="pel-badge pel-badge-warning"><span class="pel-dot"></span>Bloqueo</span>
                        <button type="button" class="pel-btn pel-btn-sm"
                                data-bs-toggle="modal" data-bs-target="#modalEditarExcepcion"
                                data-id="${ex.idExcepcion}"
                                data-agenda="${agenda.idAgenda}"
                                data-peluquero="${this.escapeHtml(peluqueroId)}"
                                data-desde="${this.escapeHtml(ex.fechaDesdeInput)}"
                                data-hasta="${this.escapeHtml(ex.fechaHastaInput)}"
                                data-motivo="${this.escapeHtml(ex.motivo)}"
                                data-agenda-desde="${this.escapeHtml(agenda.fechaDesde || '')}"
                                data-agenda-hasta="${this.escapeHtml(agenda.fechaHasta || '')}"
                                ${!esActiva ? 'disabled title="La agenda está inactiva"' : ''}>
                            <i class="bi bi-pencil"></i> Modificar
                        </button>
                        <button type="button" class="pel-btn pel-btn-sm pel-btn-ghost-danger"
                                data-bs-toggle="modal" data-bs-target="#modalEliminarExcepcion"
                                data-id="${ex.idExcepcion}"
                                data-agenda="${agenda.idAgenda}"
                                data-peluquero="${this.escapeHtml(peluqueroId)}"
                                data-motivo="${this.escapeHtml(ex.motivo)}"
                                data-rango="${this.escapeHtml(this.formatDateTime(ex.fechaDesdeInput))} — ${this.escapeHtml(this.formatDateTime(ex.fechaHastaInput))}"
                                ${!esActiva ? 'disabled title="La agenda está inactiva"' : ''}>
                            <i class="bi bi-trash"></i> Eliminar
                        </button>
                   </div>`;

            return `<div class="pel-exception-row">
                        <div>
                            <strong>${this.escapeHtml(ex.motivo)}</strong>
                            <p><i class="bi bi-clock me-1"></i>${this.escapeHtml(this.formatDateTime(ex.fechaDesdeInput))} — ${this.escapeHtml(this.formatDateTime(ex.fechaHastaInput))}</p>
                        </div>
                        ${acciones}
                    </div>`;
        }).join('');
    }

    setupModalVerAgenda() {
        const modal = document.getElementById('modalVerAgenda');
        if (!modal) return;

        modal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const idAgenda = Number(btn.getAttribute('data-agenda-id') || 0);
            const agenda = this.getAgenda(idAgenda);
            if (!agenda) return;

            const titulo = document.getElementById('ver-agenda-titulo');
            const subtitulo = document.getElementById('ver-agenda-subtitulo');
            const badges = document.getElementById('ver-agenda-badges');
            const desde = document.getElementById('ver-agenda-desde');
            const hasta = document.getElementById('ver-agenda-hasta');
            const horariosBody = document.getElementById('ver-agenda-horarios-body');
            const excBody = document.getElementById('ver-agenda-excepciones-body');
            const excCount = document.getElementById('ver-agenda-excepciones-count');
            const btnEditar = document.getElementById('ver-agenda-btn-editar');

            if (titulo) titulo.textContent = `Agenda #${agenda.idAgenda}`;
            if (subtitulo) subtitulo.textContent = `Período ${this.formatDate(agenda.fechaDesde)} — ${this.formatDate(agenda.fechaHasta)}`;
            if (badges) {
                const cls = this.badgeClassPorSituacion(agenda.situacionTemporal);
                badges.innerHTML = `<span class="pel-badge ${cls}"><span class="pel-dot"></span>${this.escapeHtml(agenda.situacionTemporal)}</span>
                    <span class="pel-caption ms-2">Estado almacenado: <strong>${this.escapeHtml(agenda.estado)}</strong></span>`;
            }
            if (desde) desde.textContent = this.formatDate(agenda.fechaDesde);
            if (hasta) hasta.textContent = this.formatDate(agenda.fechaHasta);

            const horarios = Array.isArray(agenda.horarios) ? agenda.horarios : [];
            if (horariosBody) {
                horariosBody.innerHTML = horarios.length
                    ? horarios.map(h => `<tr>
                            <td class="fw-semibold">${this.escapeHtml(h.diaNombre)}</td>
                            <td>${this.escapeHtml(h.tipoTurno)}</td>
                            <td>${this.escapeHtml(h.horaInicio)} — ${this.escapeHtml(h.horaFin)}</td>
                        </tr>`).join('')
                    : '<tr><td colspan="3" class="text-center text-muted py-3">Sin franjas horarias configuradas.</td></tr>';
            }

            const excepciones = Array.isArray(agenda.excepciones) ? agenda.excepciones : [];
            if (excCount) excCount.textContent = String(excepciones.length);
            if (excBody) {
                excBody.innerHTML = excepciones.length
                    ? excepciones.map(ex => `<div class="pel-exception-row">
                            <div>
                                <strong>${this.escapeHtml(ex.motivo)}</strong>
                                <p>${this.escapeHtml(this.formatDateTime(ex.fechaDesdeInput))} — ${this.escapeHtml(this.formatDateTime(ex.fechaHastaInput))}</p>
                            </div>
                            <span class="pel-badge pel-badge-warning"><span class="pel-dot"></span>Bloqueo</span>
                        </div>`).join('')
                    : '<p class="pel-caption mb-0">No existen excepciones registradas en esta agenda.</p>';
            }

            if (btnEditar) {
                btnEditar.setAttribute('href', `/Peluqueros/EditarAgenda/${agenda.idAgenda}`);
            }
        });
    }

    setupModalEliminarAgenda() {
        const modal = document.getElementById('modalEliminarAgenda');
        if (!modal) return;

        modal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const idAgenda = Number(btn.getAttribute('data-agenda-id') || 0);
            const agenda = this.getAgenda(idAgenda);

            const idInput = document.getElementById('del-agenda-id');
            const subEl = document.getElementById('del-agenda-subtitulo');
            const perEl = document.getElementById('del-agenda-periodo');
            const resEl = document.getElementById('del-agenda-resumen');

            if (idInput) idInput.value = String(idAgenda);
            if (subEl) subEl.textContent = `Agenda #${idAgenda}`;
            if (agenda) {
                if (perEl) perEl.textContent = `${this.formatDate(agenda.fechaDesde)} — ${this.formatDate(agenda.fechaHasta)}`;
                if (resEl) resEl.textContent = `${(agenda.horarios || []).length} franja(s) horaria(s) y ${(agenda.excepciones || []).length} excepción(es)`;
            }
        });
    }

    setupModalesExcepciones() {
        const aplicarDiaCompleto = (checkEl, desdeInput, hastaInput) => {
            if (!checkEl || !desdeInput || !hastaInput) return;
            const sync = () => {
                if (!checkEl.checked) return;
                const valDesde = (desdeInput.value || '').slice(0, 10);
                if (!valDesde) return;
                const valHastaBase = (hastaInput.value || valDesde).slice(0, 10);
                const d = new Date(`${valHastaBase < valDesde ? valDesde : valHastaBase}T12:00:00`);
                d.setDate(d.getDate() + 1);
                const yyyy = d.getFullYear();
                const mm = String(d.getMonth() + 1).padStart(2, '0');
                const dd = String(d.getDate()).padStart(2, '0');
                desdeInput.value = `${valDesde}T00:00`;
                hastaInput.value = `${yyyy}-${mm}-${dd}T00:00`;
            };
            checkEl.addEventListener('change', sync);
        };

        const modalCrear = document.getElementById('modalRegistrarExcepcion');
        if (modalCrear) {
            const chkCrear = document.getElementById('reg-exc-dia-completo');
            const inDesde = document.getElementById('reg-exc-desde');
            const inHasta = document.getElementById('reg-exc-hasta');
            aplicarDiaCompleto(chkCrear, inDesde, inHasta);

            modalCrear.addEventListener('show.bs.modal', (event) => {
                const btn = event.relatedTarget;
                const picker = document.getElementById('pel-agenda-picker-excepciones');
                const idAgenda = Number(btn?.getAttribute('data-agenda-id') || picker?.value || 0);
                const agenda = this.getAgenda(idAgenda);

                document.getElementById('reg-exc-agenda').value = String(idAgenda);
                const sub = document.getElementById('reg-exc-subtitulo');
                if (sub && agenda) {
                    sub.textContent = `Agenda #${agenda.idAgenda} · Vigencia ${this.formatDate(agenda.fechaDesde)} — ${this.formatDate(agenda.fechaHasta)}`;
                }
                if (chkCrear) chkCrear.checked = false;
                if (agenda?.fechaDesde) {
                    if (inDesde && !inDesde.value) inDesde.value = `${agenda.fechaDesde}T08:00`;
                    if (inHasta && !inHasta.value) inHasta.value = `${agenda.fechaDesde}T12:00`;
                    if (inDesde) inDesde.value = `${agenda.fechaDesde}T08:00`;
                    if (inHasta) inHasta.value = `${agenda.fechaDesde}T12:00`;
                }
                const mot = document.getElementById('reg-exc-motivo');
                if (mot) mot.value = '';
            });
        }

        const modalEditar = document.getElementById('modalEditarExcepcion');
        if (modalEditar) {
            const chkEditar = document.getElementById('edit-exc-dia-completo');
            const inDesde = document.getElementById('edit-exc-desde');
            const inHasta = document.getElementById('edit-exc-hasta');
            aplicarDiaCompleto(chkEditar, inDesde, inHasta);

            modalEditar.addEventListener('show.bs.modal', (event) => {
                const btn = event.relatedTarget;
                if (!btn) return;
                document.getElementById('edit-exc-id').value = btn.getAttribute('data-id') || '';
                document.getElementById('edit-exc-peluquero').value = btn.getAttribute('data-peluquero') || '';
                const agInput = document.getElementById('edit-exc-agenda');
                if (agInput) agInput.value = btn.getAttribute('data-agenda') || '';
                document.getElementById('edit-exc-desde').value = btn.getAttribute('data-desde') || '';
                document.getElementById('edit-exc-hasta').value = btn.getAttribute('data-hasta') || '';
                document.getElementById('edit-exc-motivo').value = btn.getAttribute('data-motivo') || '';
                if (chkEditar) chkEditar.checked = false;
            });
        }

        const modalEliminar = document.getElementById('modalEliminarExcepcion');
        if (modalEliminar) {
            modalEliminar.addEventListener('show.bs.modal', (event) => {
                const btn = event.relatedTarget;
                if (!btn) return;
                document.getElementById('del-exc-id').value = btn.getAttribute('data-id') || '';
                document.getElementById('del-exc-peluquero').value = btn.getAttribute('data-peluquero') || '';
                const agInput = document.getElementById('del-exc-agenda');
                if (agInput) agInput.value = btn.getAttribute('data-agenda') || '';
                const motEl = document.getElementById('del-exc-motivo');
                const ranEl = document.getElementById('del-exc-rango');
                if (motEl) motEl.textContent = btn.getAttribute('data-motivo') || '';
                if (ranEl) ranEl.textContent = btn.getAttribute('data-rango') || '';
            });
        }
    }

    setupValidacionesUnicidad() {
        const idEdit = () => document.getElementById('edit-peluquero-id')?.value || '0';

        const vincular = (inputId, errorId, endpoint, paramName, mensaje, getIdFn) => {
            const input = document.getElementById(inputId);
            const errorEl = document.getElementById(errorId);
            if (!input || !errorEl) return;

            input.addEventListener('blur', async () => {
                const val = input.value.trim();
                if (!val) {
                    input.classList.remove('is-invalid');
                    errorEl.textContent = '';
                    return;
                }
                try {
                    const id = getIdFn();
                    const resp = await fetch(`/Peluqueros/${endpoint}?${paramName}=${encodeURIComponent(val)}&id=${id}`);
                    if (!resp.ok) return;
                    const data = await resp.json();
                    if (data.existe) {
                        input.classList.add('is-invalid');
                        errorEl.textContent = mensaje;
                    } else {
                        input.classList.remove('is-invalid');
                        errorEl.textContent = '';
                    }
                } catch (e) {
                    console.error('Error validando unicidad:', e);
                }
            });
        };

        vincular('dniCrear', 'dniErrorCrear', 'VerificarDni', 'dni', 'Ya existe un peluquero registrado con este DNI.', () => '0');
        vincular('telefonoCrear', 'telefonoErrorCrear', 'VerificarTelefono', 'telefono', 'Ya existe un peluquero registrado con este teléfono.', () => '0');
        vincular('emailCrear', 'emailErrorCrear', 'VerificarEmail', 'email', 'Ya existe un usuario registrado con este correo electrónico.', () => '0');

        vincular('dniEditar', 'dniErrorEditar', 'VerificarDni', 'dni', 'Ya existe otro peluquero con este DNI.', idEdit);
        vincular('telefonoEditar', 'telefonoErrorEditar', 'VerificarTelefono', 'telefono', 'Ya existe otro peluquero con este teléfono.', idEdit);
        vincular('emailEditar', 'emailErrorEditar', 'VerificarEmail', 'email', 'Ya existe otro usuario con este correo electrónico.', idEdit);
    }

    setupFiltrosServicios() {
        document.querySelectorAll('[data-srv-filter]').forEach(input => {
            input.addEventListener('input', () => {
                const group = input.getAttribute('data-srv-filter');
                const term = input.value.trim().toLowerCase();
                document.querySelectorAll(`.srv-check-item[data-srv-group="${group}"]`).forEach(card => {
                    const name = card.getAttribute('data-srv-name') || '';
                    card.classList.toggle('d-none', term.length > 0 && !name.includes(term));
                });
            });
        });
    }

    crearFilaHorarioHtml() {
        return `
            <tr class="horario-row">
                <td>
                    <input type="hidden" value="0" data-field="IdHorarioDetalle" />
                    <select class="form-select form-select-sm" data-field="DiaSemana" required>
                        <option value="1">Lunes</option>
                        <option value="2">Martes</option>
                        <option value="3">Miércoles</option>
                        <option value="4">Jueves</option>
                        <option value="5">Viernes</option>
                        <option value="6">Sábado</option>
                        <option value="7">Domingo</option>
                    </select>
                </td>
                <td>
                    <select class="form-select form-select-sm" data-field="TipoTurno" required>
                        <option value="Mañana">Mañana</option>
                        <option value="Tarde">Tarde</option>
                        <option value="Noche">Noche</option>
                        <option value="Jornada Completa">Jornada Completa</option>
                        <option value="Personalizado">Personalizado</option>
                    </select>
                </td>
                <td>
                    <input type="time" value="08:00" class="form-control form-control-sm" data-field="HoraInicio" required />
                </td>
                <td>
                    <input type="time" value="12:00" class="form-control form-control-sm" data-field="HoraFin" required />
                </td>
                <td class="text-center">
                    <button type="button" class="pel-btn pel-btn-sm pel-btn-ghost-danger btn-quitar-fila" title="Quitar franja">
                        <i class="bi bi-trash"></i>
                    </button>
                </td>
            </tr>`;
    }

    reindexarLista(tbody, prefix) {
        const rows = tbody.querySelectorAll('tr');
        rows.forEach((row, idx) => {
            row.querySelectorAll('[data-field]').forEach(el => {
                const field = el.getAttribute('data-field');
                el.name = `${prefix}[${idx}].${field}`;
            });
        });
    }

    validarSolapamientosTabla(table) {
        const errorSel = table.getAttribute('data-error-box');
        const errorBox = errorSel ? document.querySelector(errorSel) : null;
        const rows = Array.from(table.querySelectorAll('tbody tr.horario-row'));
        const porDia = new Map();
        let mensaje = '';

        const form = table.closest('form');
        const estadoSelect = form?.querySelector('[name="Estado"], [name="AgendaEstado"]');
        const estadoVal = estadoSelect?.value || 'Activo';

        if (estadoVal === 'Activo' && rows.length === 0) {
            mensaje = 'Una agenda activa debe tener al menos una franja horaria.';
        }

        if (!mensaje) {
            for (const row of rows) {
                const dia = Number(row.querySelector('[data-field="DiaSemana"]')?.value || 0);
                const ini = row.querySelector('[data-field="HoraInicio"]')?.value || '';
                const fin = row.querySelector('[data-field="HoraFin"]')?.value || '';

                if (!dia || !ini || !fin) {
                    mensaje = 'Complete día, hora de inicio y hora de fin en todos los bloques.';
                    break;
                }
                if (fin <= ini) {
                    mensaje = 'La hora de finalización debe ser posterior a la hora de inicio en cada franja.';
                    break;
                }
                if (!porDia.has(dia)) porDia.set(dia, []);
                porDia.get(dia).push({ ini, fin });
            }
        }

        if (!mensaje) {
            for (const bloques of porDia.values()) {
                bloques.sort((a, b) => a.ini.localeCompare(b.ini));
                for (let i = 1; i < bloques.length; i++) {
                    if (bloques[i].ini < bloques[i - 1].fin) {
                        mensaje = 'Existen bloques horarios superpuestos en el mismo día de la semana.';
                        break;
                    }
                }
                if (mensaje) break;
            }
        }

        if (errorBox) {
            if (mensaje) {
                errorBox.textContent = mensaje;
                errorBox.classList.remove('d-none');
            } else {
                errorBox.textContent = '';
                errorBox.classList.add('d-none');
            }
        }

        return !mensaje;
    }

    actualizarResumenAgendaFormulario() {
        const panel = document.getElementById('pel-agenda-resumen-panel');
        if (!panel) return;

        const form = document.getElementById('formAgendaEditor');
        if (!form) return;

        const desde = form.querySelector('[name="FechaDesde"]')?.value || '';
        const hasta = form.querySelector('[name="FechaHasta"]')?.value || '';
        const estado = form.querySelector('[name="Estado"]')?.value || 'Activo';
        const rows = Array.from(form.querySelectorAll('tbody tr.horario-row'));
        const diasUnicos = new Set(rows.map(r => r.querySelector('[data-field="DiaSemana"]')?.value).filter(Boolean));

        const elDur = document.getElementById('res-agenda-duracion');
        const elFranjas = document.getElementById('res-agenda-franjas');
        const elDias = document.getElementById('res-agenda-dias');
        const elEstado = document.getElementById('res-agenda-estado');

        if (elFranjas) elFranjas.textContent = String(rows.length);
        if (elDias) elDias.textContent = `${diasUnicos.size} día(s)`;
        if (elEstado) elEstado.textContent = estado;

        if (elDur) {
            if (!desde) {
                elDur.textContent = 'Sin inicio definido';
            } else if (!hasta) {
                elDur.textContent = 'Sin fecha final';
            } else {
                const d1 = new Date(`${desde}T12:00:00`);
                const d2 = new Date(`${hasta}T12:00:00`);
                const diff = Math.round((d2 - d1) / 86400000) + 1;
                elDur.textContent = diff >= 1 ? `${diff} día(s)` : 'Rango inválido';
            }
        }
    }

    setupAgendaFormulario() {
        const forms = [
            document.getElementById('formAgendaEditor'),
            document.getElementById('formCrearPeluquero')
        ].filter(Boolean);

        forms.forEach(form => {
            const desdeInput = form.querySelector('[name="FechaDesde"], [name="AgendaFechaDesde"]');
            const hastaInput = form.querySelector('[name="FechaHasta"], [name="AgendaFechaHasta"]');
            const errEl = form.querySelector('[data-vigencia-error]');

            const syncBounds = () => {
                if (!desdeInput || !hastaInput) return;
                if (desdeInput.value) {
                    hastaInput.min = desdeInput.value;
                    const d = new Date(`${desdeInput.value}T12:00:00`);
                    d.setFullYear(d.getFullYear() + 1);
                    const yyyy = d.getFullYear();
                    const mm = String(d.getMonth() + 1).padStart(2, '0');
                    const dd = String(d.getDate()).padStart(2, '0');
                    hastaInput.max = `${yyyy}-${mm}-${dd}`;
                }
                this.actualizarResumenAgendaFormulario();
            };

            desdeInput?.addEventListener('change', syncBounds);
            hastaInput?.addEventListener('change', syncBounds);
            form.querySelector('[name="Estado"]')?.addEventListener('change', () => this.actualizarResumenAgendaFormulario());
            syncBounds();

            form.addEventListener('submit', (ev) => {
                if (!desdeInput || !hastaInput) return;
                const d = desdeInput.value;
                const h = hastaInput.value;
                let msg = '';

                if (d && h) {
                    if (h < d) {
                        msg = 'La fecha de finalización no puede ser anterior a la fecha de inicio.';
                    } else if (hastaInput.max && h > hastaInput.max) {
                        msg = 'La duración máxima permitida para una agenda es de un año calendario.';
                    }
                }

                if (errEl) {
                    if (msg) {
                        errEl.textContent = msg;
                        errEl.classList.remove('d-none');
                    } else {
                        errEl.textContent = '';
                        errEl.classList.add('d-none');
                    }
                }

                if (msg) {
                    ev.preventDefault();
                }
            });
        });
    }

    setupTablasHorarios() {
        document.querySelectorAll('.btn-agregar-horario').forEach(btn => {
            btn.addEventListener('click', () => {
                const targetSel = btn.getAttribute('data-target');
                const tbody = targetSel ? document.querySelector(targetSel) : null;
                if (!tbody) return;
                tbody.insertAdjacentHTML('beforeend', this.crearFilaHorarioHtml());
                const prefix = tbody.getAttribute('data-horario-list') || 'Horarios';
                this.reindexarLista(tbody, prefix);
                const table = tbody.closest('table[data-horario-table="true"]');
                if (table) this.validarSolapamientosTabla(table);
                this.actualizarResumenAgendaFormulario();
            });
        });

        document.addEventListener('click', (ev) => {
            const btn = ev.target.closest('.btn-quitar-fila');
            if (!btn) return;
            const row = btn.closest('tr');
            const tbody = row?.closest('tbody');
            if (!row || !tbody) return;
            row.remove();
            const hPrefix = tbody.getAttribute('data-horario-list');
            const ePrefix = tbody.getAttribute('data-excepcion-list');
            if (hPrefix) this.reindexarLista(tbody, hPrefix);
            if (ePrefix) this.reindexarLista(tbody, ePrefix);

            const table = tbody.closest('table[data-horario-table="true"]');
            if (table) this.validarSolapamientosTabla(table);
            this.actualizarResumenAgendaFormulario();
        });

        document.querySelectorAll('table[data-horario-table="true"]').forEach(table => {
            const form = table.closest('form');
            const tbody = table.querySelector('tbody');
            if (!form || !tbody) return;

            table.addEventListener('change', () => {
                this.validarSolapamientosTabla(table);
                this.actualizarResumenAgendaFormulario();
            });

            form.addEventListener('submit', (ev) => {
                const prefix = tbody.getAttribute('data-horario-list') || 'Horarios';
                this.reindexarLista(tbody, prefix);
                if (!this.validarSolapamientosTabla(table)) {
                    ev.preventDefault();
                }
            });
        });
    }

    setupTablasExcepcionesIniciales() {
        document.querySelectorAll('.btn-agregar-excepcion').forEach(btn => {
            btn.addEventListener('click', () => {
                const targetSel = btn.getAttribute('data-target');
                const tbody = targetSel ? document.querySelector(targetSel) : null;
                if (!tbody) return;

                tbody.insertAdjacentHTML('beforeend', `
                    <tr class="excepcion-row">
                        <td><input type="datetime-local" class="form-control form-control-sm" data-field="FechaDesde" required /></td>
                        <td><input type="datetime-local" class="form-control form-control-sm" data-field="FechaHasta" required /></td>
                        <td><input type="text" class="form-control form-control-sm" data-field="Motivo" maxlength="150" placeholder="Vacaciones, licencia, examen..." required /></td>
                        <td class="text-center">
                            <button type="button" class="pel-btn pel-btn-sm pel-btn-ghost-danger btn-quitar-fila">
                                <i class="bi bi-trash"></i>
                            </button>
                        </td>
                    </tr>`);

                const prefix = tbody.getAttribute('data-excepcion-list') || 'ExcepcionesIniciales';
                this.reindexarLista(tbody, prefix);
            });
        });

        document.querySelectorAll('tbody[data-excepcion-list]').forEach(tbody => {
            const form = tbody.closest('form');
            if (!form) return;
            form.addEventListener('submit', () => {
                const prefix = tbody.getAttribute('data-excepcion-list') || 'ExcepcionesIniciales';
                this.reindexarLista(tbody, prefix);
            });
        });
    }
}

document.addEventListener('DOMContentLoaded', () => {
    window.peluquerosManager = new PeluquerosManager();
});
