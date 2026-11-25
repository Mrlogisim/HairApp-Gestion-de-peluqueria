// wwwroot/js/equipamientos.js
document.addEventListener('DOMContentLoaded', () => {
    document.querySelectorAll('.alert-dismissible').forEach(alertEl => {
        setTimeout(() => {
            if (alertEl.isConnected && typeof bootstrap !== 'undefined') {
                bootstrap.Alert.getOrCreateInstance(alertEl).close();
            }
        }, 6000);
    });

    // Sincronizar filtro "Solo sin categoría" con selector de categoría
    const chkSinCategoria = document.getElementById('filtro-sin-categoria');
    const selCategoria = document.getElementById('filtro-categoria');
    if (chkSinCategoria && selCategoria) {
        const syncCategoriaFiltro = () => {
            if (chkSinCategoria.checked) {
                selCategoria.value = '';
                selCategoria.disabled = true;
            } else {
                selCategoria.disabled = false;
            }
        };
        syncCategoriaFiltro();
        chkSinCategoria.addEventListener('change', syncCategoriaFiltro);
    }

    // Regla cliente: si hay número de serie, cantidad debe ser 1
    function vincularReglaNumeroSerie(serieInputId, cantidadInputId, alertaId, formId) {
        const serieEl = document.getElementById(serieInputId);
        const cantEl = document.getElementById(cantidadInputId);
        const alertaEl = document.getElementById(alertaId);
        const formEl = document.getElementById(formId);
        if (!serieEl || !cantEl) return;

        const actualizar = () => {
            const tieneSerie = serieEl.value.trim().length > 0;
            if (tieneSerie) {
                cantEl.value = '1';
                cantEl.max = '1';
                alertaEl?.classList.remove('d-none');
            } else {
                cantEl.removeAttribute('max');
                alertaEl?.classList.add('d-none');
            }
        };

        serieEl.addEventListener('input', actualizar);
        cantEl.addEventListener('input', () => {
            if (serieEl.value.trim().length > 0 && parseInt(cantEl.value || '1', 10) !== 1) {
                alertaEl?.classList.remove('d-none');
            }
        });

        formEl?.addEventListener('submit', event => {
            const tieneSerie = serieEl.value.trim().length > 0;
            const cant = parseInt(cantEl.value || '0', 10);
            if (tieneSerie && cant !== 1) {
                event.preventDefault();
                alertaEl?.classList.remove('d-none');
                cantEl.focus();
            }
        });
    }

    vincularReglaNumeroSerie('crear-eq-serie', 'crear-eq-cantidad', 'crear-eq-serial-alerta', 'form-crear-equipamiento');
    vincularReglaNumeroSerie('edit-eq-serie', 'edit-eq-cantidad', 'edit-eq-serial-alerta', 'form-editar-equipamiento');

    // Modal Editar Equipamiento
    document.querySelectorAll('.btn-editar-equipamiento').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const modalEl = document.getElementById('modalEditarEquipamiento');
            if (!id || !modalEl) return;

            try {
                const resp = await fetch(`/Equipamientos/DetalleJson?id=${id}`);
                if (!resp.ok) throw new Error('No se pudo cargar la información del equipamiento.');
                const d = await resp.json();

                document.getElementById('edit-eq-id').value = d.id;
                document.getElementById('edit-eq-nombre').value = d.nombre || '';
                document.getElementById('edit-eq-marca').value = d.marca || '';
                document.getElementById('edit-eq-serie').value = d.nroSerie || '';
                const cantEl = document.getElementById('edit-eq-cantidad');
                cantEl.value = d.cantidad || 1;
                if ((d.nroSerie || '').trim().length > 0) {
                    cantEl.max = '1';
                    document.getElementById('edit-eq-serial-alerta')?.classList.remove('d-none');
                } else {
                    cantEl.removeAttribute('max');
                    document.getElementById('edit-eq-serial-alerta')?.classList.add('d-none');
                }
                document.getElementById('edit-eq-estado').value = d.estado || 'Activo';
                document.getElementById('edit-eq-turnos-alerta')?.classList.toggle('d-none', !d.tieneTurnosAsociados);

                const seleccionados = new Set((d.categoriasIds || []).map(x => Number(x)));
                document.querySelectorAll('.edit-eq-cat-check').forEach(chk => {
                    chk.checked = seleccionados.has(Number(chk.value));
                });

                bootstrap.Modal.getOrCreateInstance(modalEl).show();
            } catch (err) {
                alert(err.message || 'Error al cargar el equipamiento.');
            }
        });
    });

    // Modal Confirmar Desactivación / Eliminación con consulta previa de impacto/turnos
    document.querySelectorAll('.btn-accion-equipamiento').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const accion = btn.getAttribute('data-accion');
            const modalEl = document.getElementById('modalConfirmarEquipamiento');
            const formEl = document.getElementById('form-confirmar-equipamiento');
            const tituloEl = document.getElementById('conf-eq-titulo');
            const nombreEl = document.getElementById('conf-eq-nombre');
            const msgEl = document.getElementById('conf-eq-mensaje');
            const submitEl = document.getElementById('conf-eq-submit');
            if (!id || !accion || !modalEl || !formEl) return;

            document.getElementById('conf-eq-id').value = id;
            nombreEl.textContent = `#${id}`;
            submitEl.disabled = true;
            msgEl.className = 'alert alert-info mb-0';
            msgEl.textContent = 'Verificando asociaciones con categorías, servicios y turnos...';

            if (accion === 'Desactivar') {
                tituloEl.innerHTML = '<i class="bi bi-slash-circle me-2"></i>Desactivar Equipamiento';
                formEl.setAttribute('action', '/Equipamientos/Desactivar');
                submitEl.className = 'btn btn-warning';
                submitEl.textContent = 'Confirmar Desactivación';
            } else {
                tituloEl.innerHTML = '<i class="bi bi-trash3 me-2"></i>Eliminar Equipamiento';
                formEl.setAttribute('action', '/Equipamientos/Eliminar');
                submitEl.className = 'btn btn-danger';
                submitEl.textContent = 'Confirmar Eliminación';
            }

            bootstrap.Modal.getOrCreateInstance(modalEl).show();

            try {
                const resp = await fetch(`/Equipamientos/ResumenEliminacion?id=${id}`);
                if (!resp.ok) throw new Error('No se pudo consultar el estado del equipamiento.');
                const r = await resp.json();

                nombreEl.textContent = r.nombre || `#${id}`;
                if (r.tieneTurnosAsociados) {
                    msgEl.className = 'alert alert-danger mb-0';
                    msgEl.textContent = r.mensajeAdvertencia;
                    submitEl.disabled = true;
                } else if (accion === 'Desactivar') {
                    msgEl.className = r.cantidadServicios > 0 ? 'alert alert-warning mb-0' : 'alert alert-info mb-0';
                    msgEl.textContent = r.cantidadServicios > 0
                        ? `Este equipamiento está asociado a ${r.cantidadServicios} servicio(s) sin turnos registrados (${(r.nombresServicios || []).join(', ')}). Pasará a estado Inactivo conservando sus asociaciones.`
                        : 'El equipamiento pasará a estado Inactivo.';
                    submitEl.disabled = false;
                } else {
                    msgEl.className = (r.cantidadServicios > 0 || r.cantidadCategorias > 0) ? 'alert alert-warning mb-0' : 'alert alert-info mb-0';
                    msgEl.textContent = r.mensajeAdvertencia;
                    submitEl.disabled = false;
                }
            } catch (err) {
                msgEl.className = 'alert alert-danger mb-0';
                msgEl.textContent = err.message || 'Error al verificar las restricciones.';
                submitEl.disabled = true;
            }
        });
    });
});
