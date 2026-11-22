// wwwroot/js/inventario.js
document.addEventListener('DOMContentLoaded', () => {
    // Auto-cierre de alertas TempData
    document.querySelectorAll('.alert-dismissible').forEach(alertEl => {
        setTimeout(() => {
            if (alertEl.isConnected && typeof bootstrap !== 'undefined') {
                bootstrap.Alert.getOrCreateInstance(alertEl).close();
            }
        }, 6000);
    });

    // ------------------------------------------------------------------
    // 1. Tipos de Insumo: modal Editar y modal Detalle
    // ------------------------------------------------------------------
    const modalEditarTipo = document.getElementById('modalEditarTipo');
    if (modalEditarTipo) {
        modalEditarTipo.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            document.getElementById('edit-tipo-id').value = btn.getAttribute('data-id');
            document.getElementById('edit-tipo-nombre').value = btn.getAttribute('data-nombre') || '';
            document.getElementById('edit-tipo-marca').value = btn.getAttribute('data-marca') || '';
            document.getElementById('edit-tipo-unidad').value = btn.getAttribute('data-unidad') || '';
            document.getElementById('edit-tipo-contenido').value = btn.getAttribute('data-contenido') || '';
            document.getElementById('edit-tipo-stockminimo').value = btn.getAttribute('data-stockminimo') || '1';
            document.getElementById('edit-tipo-estado').value = btn.getAttribute('data-estado') || 'Activo';
        });
    }

    document.querySelectorAll('.btn-detalle-tipo').forEach(btn => {
        btn.addEventListener('click', async () => {
            const id = btn.getAttribute('data-id');
            const body = document.getElementById('detalle-tipo-body');
            const modalEl = document.getElementById('modalDetalleTipo');
            if (!body || !modalEl) return;

            body.innerHTML = '<p class="text-muted">Cargando detalles...</p>';
            document.getElementById('detalle-tipo-link-lotes').href = `/Insumos/Lotes?idTipoInsumo=${id}`;
            document.getElementById('detalle-tipo-link-unidades').href = `/Insumos/Unidades?idTipoInsumo=${id}`;
            bootstrap.Modal.getOrCreateInstance(modalEl).show();

            try {
                const resp = await fetch(`/Insumos/DetalleTipo?id=${id}`);
                if (!resp.ok) throw new Error('No se pudo cargar el detalle.');
                const d = await resp.json();

                const lotesHtml = d.lotes && d.lotes.length > 0
                    ? `<table class="table table-sm table-striped mt-2 mb-0">
                        <thead><tr><th>Lote</th><th>Ingreso</th><th>Vencimiento</th><th>Envases (Act/Tot)</th><th>Proveedor</th></tr></thead>
                        <tbody>${d.lotes.map(l => `
                            <tr>
                                <td><a href="/Insumos/DetalleLote/${l.idLote}">${l.nroLote}</a></td>
                                <td>${l.fechaIngreso}</td>
                                <td>${l.fechaVencimiento}</td>
                                <td>${l.envasesActivos} / ${l.cantidadEnvases}</td>
                                <td>${l.proveedor}</td>
                            </tr>`).join('')}</tbody>
                       </table>`
                    : '<p class="text-muted small mb-0">Sin lotes registrados aún.</p>';

                body.innerHTML = `
                    <div class="row g-2 mb-3">
                        <div class="col-md-6"><strong>Producto:</strong> ${d.nombre}</div>
                        <div class="col-md-3"><strong>Marca:</strong> ${d.marca}</div>
                        <div class="col-md-3"><strong>Estado:</strong> <span class="badge ${d.estado === 'Activo' ? 'bg-success' : 'bg-secondary'}">${d.estado}</span></div>
                        <div class="col-md-4"><strong>Presentación:</strong> ${d.contenidoNeto} ${d.unidadMedida}</div>
                        <div class="col-md-4"><strong>Stock Mínimo:</strong> ${d.stockMinimo} envases</div>
                        <div class="col-md-4"><strong>Disponibles:</strong> ${d.envasesDisponibles} (${d.envasesCerrados} cerr., ${d.envasesAbiertos} ab.)</div>
                    </div>
                    <div class="alert ${d.bajoStock ? 'alert-warning' : 'alert-info'} py-2 small">
                        Cantidad total utilizable disponible: <strong>${d.cantidadTotalRestante} ${d.unidadMedida}</strong>
                        ${d.bajoStock ? ' — <strong>Atención: bajo stock mínimo</strong>' : ''}
                    </div>
                    <h6 class="fw-semibold mt-3">Lotes asociados</h6>
                    ${lotesHtml}`;
            } catch (err) {
                body.innerHTML = `<div class="alert alert-danger">${err.message}</div>`;
            }
        });
    });

    // ------------------------------------------------------------------
    // 2. Lotes: compra nueva vs existente, cálculo total y modales
    // ------------------------------------------------------------------
    const chkCompraExistente = document.getElementById('chk-usar-compra-existente');
    if (chkCompraExistente) {
        const bloqueExistente = document.getElementById('bloque-compra-existente');
        const bloqueNueva = document.getElementById('bloque-compra-nueva');
        chkCompraExistente.addEventListener('change', () => {
            const usarExistente = chkCompraExistente.checked;
            bloqueExistente?.classList.toggle('d-none', !usarExistente);
            bloqueNueva?.classList.toggle('d-none', usarExistente);
        });
    }

    const inputCantEnvases = document.getElementById('lote-cantidad-envases');
    const inputCostoUnit = document.getElementById('lote-costo-unitario');
    const inputTotalCompra = document.getElementById('lote-total-compra');
    const previewEnvases = document.getElementById('lote-preview-envases');

    function actualizarCalculoLote() {
        const cant = parseInt(inputCantEnvases?.value || '0', 10) || 0;
        const costo = parseFloat(inputCostoUnit?.value || '0') || 0;
        if (inputTotalCompra && cant > 0 && costo > 0) {
            inputTotalCompra.value = (cant * costo).toFixed(2);
        }
        if (previewEnvases) {
            previewEnvases.innerHTML = `<i class="bi bi-info-circle me-1"></i>Se generarán automáticamente <strong>${cant}</strong> envases físicos en estado <strong>Cerrado</strong> al confirmar.`;
        }
    }
    inputCantEnvases?.addEventListener('input', actualizarCalculoLote);
    inputCostoUnit?.addEventListener('input', actualizarCalculoLote);

    const modalModificarLote = document.getElementById('modalModificarLote');
    if (modalModificarLote) {
        modalModificarLote.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            document.getElementById('edit-lote-id').value = btn.getAttribute('data-id');
            document.getElementById('edit-lote-nro').value = btn.getAttribute('data-nro') || '';
            document.getElementById('edit-lote-vencimiento').value = btn.getAttribute('data-vencimiento') || '';
            document.getElementById('edit-lote-costo').value = btn.getAttribute('data-costo') || '';
        });
    }

    const modalBajaLote = document.getElementById('modalBajaLote');
    if (modalBajaLote) {
        modalBajaLote.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            document.getElementById('baja-lote-id').value = btn.getAttribute('data-id');
            document.getElementById('baja-lote-nombre').textContent = btn.getAttribute('data-nombre') || '';
        });
    }

    // ------------------------------------------------------------------
    // 3. Insumos individuales: prellenado, modales y advertencia servicios
    // ------------------------------------------------------------------
    const selectAltaIndivTipo = document.getElementById('select-alta-indiv-tipo');
    if (selectAltaIndivTipo) {
        selectAltaIndivTipo.addEventListener('change', () => {
            const opt = selectAltaIndivTipo.options[selectAltaIndivTipo.selectedIndex];
            const contenido = opt?.getAttribute('data-contenido');
            const unidad = opt?.getAttribute('data-unidad');
            const inputCant = document.getElementById('alta-indiv-cantidad');
            const hint = document.getElementById('alta-indiv-unidad-hint');
            if (contenido && inputCant) {
                inputCant.value = contenido;
            }
            if (hint) {
                hint.textContent = contenido && unidad ? `Contenido neto estándar del catálogo: ${contenido} ${unidad}` : '';
            }
        });
    }

    const modalMovRapido = document.getElementById('modalMovimientoRapido');
    if (modalMovRapido) {
        modalMovRapido.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            document.getElementById('mov-rapido-insumo-id').value = btn.getAttribute('data-id');
            document.getElementById('mov-rapido-insumo-label').textContent = btn.getAttribute('data-label') || '';
        });
    }

    const modalModInsumo = document.getElementById('modalModificarInsumo');
    if (modalModInsumo) {
        modalModInsumo.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            document.getElementById('edit-insumo-id').value = btn.getAttribute('data-id');
            document.getElementById('edit-insumo-apertura').value = btn.getAttribute('data-apertura') || '';
            document.getElementById('edit-insumo-cantidad').value = btn.getAttribute('data-cantidad') || '0';
            document.getElementById('edit-insumo-estado').value = btn.getAttribute('data-estado') || 'Cerrado';
            const unidad = btn.getAttribute('data-unidad');
            document.getElementById('edit-insumo-unidad-hint').textContent = unidad ? `(${unidad})` : '';
        });
    }

    const modalBajaInsumo = document.getElementById('modalBajaInsumo');
    if (modalBajaInsumo) {
        modalBajaInsumo.addEventListener('show.bs.modal', async event => {
            const btn = event.relatedTarget;
            const idInsumo = btn.getAttribute('data-id');
            const idTipo = btn.getAttribute('data-idtipo');
            document.getElementById('baja-insumo-id').value = idInsumo;
            document.getElementById('baja-insumo-label').textContent = btn.getAttribute('data-label') || '';

            const alerta = document.getElementById('baja-insumo-servicios-alerta');
            alerta.classList.add('d-none');
            alerta.textContent = '';

            if (idTipo) {
                try {
                    const resp = await fetch(`/Insumos/ServiciosAsociadosTipo?idTipoInsumo=${idTipo}`);
                    if (resp.ok) {
                        const data = await resp.json();
                        if (data.servicios && data.servicios.length > 0) {
                            alerta.textContent = `Atención: este producto está asociado a los siguientes servicios activos: ${data.servicios.join(', ')}.`;
                            alerta.classList.remove('d-none');
                        }
                    }
                } catch { /* ignorar error de red en alerta informativa */ }
            }
        });
    }

    // ------------------------------------------------------------------
    // 4. Alta rápida de TipoInsumo (<<extend>> desde Lotes e Insumos)
    // ------------------------------------------------------------------
    const modalTipoRapido = document.getElementById('modalAltaTipoRapido');
    if (modalTipoRapido) {
        modalTipoRapido.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            const target = btn?.getAttribute('data-target-select');
            if (target) {
                document.getElementById('rapido-tipo-target-select').value = target;
            }
            const errBox = document.getElementById('rapido-tipo-error');
            errBox?.classList.add('d-none');
        });
    }

    const formTipoRapido = document.getElementById('form-alta-tipo-rapido');
    if (formTipoRapido) {
        formTipoRapido.addEventListener('submit', async event => {
            event.preventDefault();
            const errBox = document.getElementById('rapido-tipo-error');
            errBox?.classList.add('d-none');

            try {
                const formData = new FormData(formTipoRapido);
                const resp = await fetch('/Insumos/CrearTipoRapidoJson', {
                    method: 'POST',
                    body: formData
                });
                const res = await resp.json();
                if (!res.success) {
                    if (errBox) {
                        errBox.textContent = res.message || 'No se pudo registrar el tipo de insumo.';
                        errBox.classList.remove('d-none');
                    }
                    return;
                }

                const targetId = document.getElementById('rapido-tipo-target-select').value;
                const selectEl = document.getElementById(targetId);
                if (selectEl && res.item) {
                    const marcaTxt = res.item.marca ? ` (${res.item.marca})` : '';
                    const opt = new Option(
                        `${res.item.nombre}${marcaTxt} — ${res.item.contenidoNeto} ${res.item.unidadMedida}`,
                        res.item.id,
                        true,
                        true
                    );
                    opt.setAttribute('data-contenido', res.item.contenidoNeto);
                    opt.setAttribute('data-unidad', res.item.unidadMedida);
                    selectEl.add(opt);
                    selectEl.dispatchEvent(new Event('change'));
                }

                formTipoRapido.reset();
                bootstrap.Modal.getInstance(modalTipoRapido)?.hide();
            } catch (err) {
                if (errBox) {
                    errBox.textContent = 'Error de comunicación: ' + err.message;
                    errBox.classList.remove('d-none');
                }
            }
        });
    }
});
