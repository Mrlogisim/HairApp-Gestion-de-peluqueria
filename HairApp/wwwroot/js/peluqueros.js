// wwwroot/js/peluqueros.js
class PeluquerosManager {
    constructor() {
        this.init();
    }

    init() {
        this.setupModalBaja();
        this.setupModalEditarExcepcion();
        this.setupValidacionesUnicidad();
        this.setupFiltrosServicios();
        this.setupTablasHorarios();
        this.setupTablasExcepcionesIniciales();
        this.setupAutoCloseAlerts();
    }

    setupAutoCloseAlerts() {
        document.querySelectorAll('.alert-dismissible').forEach(alert => {
            setTimeout(() => {
                if (alert.isConnected && typeof bootstrap !== 'undefined') {
                    bootstrap.Alert.getOrCreateInstance(alert).close();
                }
            }, 6000);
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

    setupModalEditarExcepcion() {
        const modal = document.getElementById('modalEditarExcepcion');
        if (!modal) return;
        modal.addEventListener('show.bs.modal', (event) => {
            const btn = event.relatedTarget;
            if (!btn) return;
            document.getElementById('edit-exc-id').value = btn.getAttribute('data-id') || '';
            document.getElementById('edit-exc-peluquero').value = btn.getAttribute('data-peluquero') || '';
            document.getElementById('edit-exc-desde').value = btn.getAttribute('data-desde') || '';
            document.getElementById('edit-exc-hasta').value = btn.getAttribute('data-hasta') || '';
            document.getElementById('edit-exc-motivo').value = btn.getAttribute('data-motivo') || '';
        });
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
                    <button type="button" class="btn btn-outline-danger btn-sm btn-quitar-fila">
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

    setupTablasHorarios() {
        document.querySelectorAll('.btn-agregar-horario').forEach(btn => {
            btn.addEventListener('click', () => {
                const targetSel = btn.getAttribute('data-target');
                const tbody = targetSel ? document.querySelector(targetSel) : null;
                if (!tbody) return;
                tbody.insertAdjacentHTML('beforeend', this.crearFilaHorarioHtml());
                const prefix = tbody.getAttribute('data-horario-list') || 'Horarios';
                this.reindexarLista(tbody, prefix);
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
        });

        document.querySelectorAll('table[data-horario-table="true"]').forEach(table => {
            const form = table.closest('form');
            const tbody = table.querySelector('tbody');
            if (!form || !tbody) return;

            table.addEventListener('change', () => this.validarSolapamientosTabla(table));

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
                        <td><input type="text" class="form-control form-control-sm" data-field="Motivo" maxlength="150" placeholder="Licencia, capacitación..." required /></td>
                        <td class="text-center">
                            <button type="button" class="btn btn-outline-danger btn-sm btn-quitar-fila">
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
