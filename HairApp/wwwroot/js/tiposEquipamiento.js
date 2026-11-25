// wwwroot/js/tiposEquipamiento.js
document.addEventListener('DOMContentLoaded', () => {
    document.querySelectorAll('.alert-dismissible').forEach(alertEl => {
        setTimeout(() => {
            if (alertEl.isConnected && typeof bootstrap !== 'undefined') {
                bootstrap.Alert.getOrCreateInstance(alertEl).close();
            }
        }, 6000);
    });

    const modalEditar = document.getElementById('modalEditarTipoEquipamiento');
    if (modalEditar) {
        modalEditar.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            if (!btn) return;
            document.getElementById('edit-teq-id').value = btn.getAttribute('data-id') || '';
            document.getElementById('edit-teq-nombre').value = btn.getAttribute('data-nombre') || '';
            document.getElementById('edit-teq-descripcion').value = btn.getAttribute('data-descripcion') || '';
            document.getElementById('edit-teq-estado').value = btn.getAttribute('data-estado') || 'Activo';
        });
    }

    const modalEliminar = document.getElementById('modalEliminarTipoEquipamiento');
    if (modalEliminar) {
        modalEliminar.addEventListener('show.bs.modal', event => {
            const btn = event.relatedTarget;
            if (!btn) return;
            const id = btn.getAttribute('data-id') || '';
            const nombre = btn.getAttribute('data-nombre') || '';
            const cantidad = parseInt(btn.getAttribute('data-cantidad') || '0', 10) || 0;

            document.getElementById('del-teq-id').value = id;
            document.getElementById('del-teq-nombre').textContent = nombre;

            const box = document.getElementById('del-teq-advertencia');
            if (cantidad > 0) {
                box.className = 'alert alert-warning mb-0';
                box.textContent = `Esta categoría está asociada a ${cantidad} equipamiento(s). Si la elimina, los equipamientos se conservarán junto con sus servicios asociados y únicamente perderán esta clasificación. ¿Desea continuar?`;
            } else {
                box.className = 'alert alert-info mb-0';
                box.textContent = 'Esta categoría no tiene equipamientos asociados. Al confirmar se eliminará de forma permanente.';
            }
        });
    }
});
