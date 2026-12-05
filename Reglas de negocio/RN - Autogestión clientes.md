# Reglas de negocio — Autogestión de clientes de HairApp

**Versión:** 1.0 — 02/12/2026. **Estado:** propuesta de especificación para revisión; no implica implementación ni aprobación de todas las decisiones nuevas.

## Alcance y criterio de aplicación

Portal web exclusivo del rol Cliente: cuenta, autenticación, perfil, reserva anticipada, calendario, historial, modificación y cancelación, promociones y reseñas. La landing page pública se especificará por separado. No incluye reportes, pagos online, ni ejecución de PA-1, PA-2 o PA-3. Las reglas de la sección 7 son bases futuras, no autorización para construir procesos automáticos. Los IDs `RN-AC` son nuevos y no sustituyen `RN-CLI` de gestión administrativa.

Las descripciones incluyen su origen: los UC/IRQ indican trazabilidad documental; las menciones al informe o DER indican evidencia técnica; las propuestas, adaptaciones y decisiones pendientes no son requisitos ya aprobados. Cuando una regla quede condicionada a una decisión o cambio de modelo, Antigravity deberá documentar el bloqueo y no inventar atributos, tablas, estados, umbrales ni migraciones. Las reglas complementarias de seguridad e integridad constituyen una propuesta de mínimo técnico para el portal.

**Fuentes consultadas:**

- [SRS: 1-Requisitos - HairApp.docx](https://docs.google.com/document/d/10X0ZOv98CF8fVFFUJcXe4ZOSsi6FvGko/edit): OBJ-01, OBJ-02, OBJ-07, OBJ-09, OBJ-10, OBJ-11; IRQ-01, IRQ-03, IRQ-04, IRQ-06, IRQ-07; ACT-03; UC-02 a UC-05, UC-09 a UC-27 y casos de promociones pertinentes. El ID UC-22 se repite para recuperación de contraseña y cierre de sesión; se distingue por nombre. UC-26 describe inhabilitación automática por ausencias. UC-27 es opcional.
- [DER: Modelo de datos HairApp.png.png](https://drive.google.com/file/d/1tp0CiIcbmFndblU09UBVbfRcgq03AXVM/view), modificación del 28/11/2026.
- `INFORME_ESTADO_HAIRAPP_2026-12-02_0816.md`, commit `1e0d228`, especialmente secciones 2, 3, 7, 8, 10 y 11. Auditoría estática: compilación, ejecución de pruebas y esquema físico PostgreSQL no verificados.
- Decisiones de alcance del usuario del 02/12/2026 y reglas administrativas previas.

## Reglas de negocio

### 1. Registro, identidad y acceso

| **RN-AC-01** | **Autorregistro exclusivo de clientes** |
| --- | --- |
| **Descripción** | El visitante podrá crear una cuenta web únicamente con el rol Cliente. El rol será determinado por el servidor y no por los datos enviados desde el formulario. El alta de peluqueros continuará siendo interna y no se ofrecerá autorregistro de administradores. *Origen: UC-17; decisión de alcance solicitada.* |

| **RN-AC-02** | **Integridad del alta web** |
| --- | --- |
| **Descripción** | El registro deberá crear o vincular un Usuario y su Cliente correspondiente, establecer IdRol y asignar el rol Cliente mediante Identity (UsuarioRoles). La cuenta solo se considerará creada si todas las operaciones necesarias se completan correctamente; ante un fallo no deberán quedar registros parciales ni sesiones iniciadas. *Origen: Informe P-01; propuesta de integridad.* |

| **RN-AC-03** | **Datos de registro** |
| --- | --- |
| **Descripción** | Se solicitarán nombre, apellido, correo electrónico, teléfono, fecha de nacimiento, contraseña y confirmación. El DNI será opcional según IRQ-01; si se proporciona se validará. La dirección no se solicitará hasta decidir su representación en el modelo. Los campos obligatorios deberán estar completos, el correo y teléfono ser válidos y la fecha de nacimiento no ser futura. *Origen: UC-17, IRQ-01; DNI opcional resuelve contradicción documental, pendiente de ratificación.* |

| **RN-AC-04** | **Identificadores y duplicidad** |
| --- | --- |
| **Descripción** | No se podrá crear una segunda cuenta web con el mismo correo electrónico normalizado ni con un DNI ya asociado cuando se informe. El teléfono podrá ser compartido si se respeta la validación administrativa vigente; no será prueba suficiente de identidad. La divergencia con la unicidad de teléfono del UC-17 deberá resolverse antes del alta web definitiva. *Origen: UC-17, IRQ-01, informe módulo Clientes; propuesta para compatibilidad.* |

| **RN-AC-05** | **Cliente presencial que solicita cuenta** |
| --- | --- |
| **Descripción** | Cuando exista un perfil de atención presencial, se deberá evitar duplicar su historial. Solo podrá vincularse una cuenta a dicho perfil mediante verificación de titularidad y un procedimiento autorizado; no se asociará automáticamente por coincidencia de teléfono, DNI o nombre. Ante coincidencia ambigua se derivará a gestión administrativa. Se preservará el id_cliente y sus relaciones. *Origen: UC-02, UC Modificar cliente; propuesta, mecanismo de verificación pendiente.* |

| **RN-AC-06** | **Cuentas web incompletas existentes** |
| --- | --- |
| **Descripción** | Las cuentas existentes con IdRol Cliente pero sin Cliente asociado o sin UsuarioRoles deberán identificarse y regularizarse de manera controlada, sin duplicar clientes ni otorgar privilegios adicionales. No se habilitará la autogestión de una cuenta inconsistente hasta corregirla. *Origen: Informe P-01; propuesta.* |

| **RN-AC-07**    | **Contraseñas seguras**                                                                                                                                                                                                                                                   |
| --------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Descripción** | Las contraseñas deberán cumplir la política configurada en Identity y coincidir con su confirmación cuando corresponda. Nunca se almacenarán ni mostrarán en texto plano, ni se registrarán en auditoría. *Origen: UC-17, UC-22 Recuperar contraseña; propuesta técnica.* |

| **RN-AC-08** | **Resultado del registro** |
| --- | --- |
| **Descripción** | Tras completar el alta y su auditoría, se informará el éxito y se redirigirá al inicio de sesión, conforme al UC-17. Si se requiere confirmación de correo, se deberá completar el flujo configurado antes de acceder. No se informará éxito ante un fallo de persistencia. *Origen: UC-17; confirmación de correo propuesta, pendiente de configuración.* |

| **RN-AC-09** | **Inicio de sesión** |
| --- | --- |
| **Descripción** | El cliente accederá mediante correo electrónico y contraseña. Se validarán credenciales y estado de cuenta, relación Cliente y rol. Las cuentas activas y consistentes podrán acceder al portal; las bajas e inhabilitaciones se tratarán conforme a sus reglas específicas. Los errores de credenciales serán genéricos. *Origen: UC-20; informe Login.* |

| **RN-AC-10** | **Redirección por rol** |
| --- | --- |
| **Descripción** | El inicio de sesión será común. Administrador accederá a gestión administrativa, Peluquero a su perfil o panel y Cliente a su portal. Un retorno solicitado solo se utilizará si es local y autorizado para el usuario; no se habilitará el acceso por el mero hecho de redirigir. *Origen: Propuesta de navegación y seguridad.* |

| **RN-AC-11** | **Acceso exclusivo al portal** |
| --- | --- |
| **Descripción** | El portal y sus acciones requerirán una cuenta autenticada, activa y con rol Cliente, salvo los flujos públicos expresamente previstos. No se otorgarán permisos administrativos a clientes ni se reutilizarán endpoints de gestión interna sin restricciones. *Origen: OBJ-07, UC-20, informe P-02; propuesta.* |

| **RN-AC-12** | **Titularidad de los recursos** |
| --- | --- |
| **Descripción** | El sistema determinará el id_cliente desde el usuario autenticado. Toda consulta, modificación, cancelación, reseña o selección de beneficio comprobará la titularidad en servidor, incluso mediante URL, peticiones AJAX o datos manipulados. No se permitirá consultar datos de terceros. *Origen: UC-13 a UC-16, UC-18, UC-23; propuesta de seguridad.* |

| **RN-AC-13** | **Cierre de sesión** |
| --- | --- |
| **Descripción** | El cliente podrá cerrar su sesión; se invalidará la sesión correspondiente, se registrará el cierre en auditoría y se retornará a la landing o al acceso público. *Origen: UC-22 Cerrar sesión cliente; informe Clientes.* |

| **RN-AC-14** | **Protección ante intentos de acceso** |
| --- | --- |
| **Descripción** | Se utilizarán las protecciones de Identity y la configuración vigente de bloqueo temporal, si corresponde. Se aplicará antifalsificación a las operaciones que cambien datos, validación en servidor y control de campos editables; no se revelarán secretos ni información de terceros. *Origen: UC-20 excepción 6c; OBJ-07; propuesta técnica.* |

### 2. Perfil y ciclo de vida de la cuenta

| **RN-AC-15** | **Consulta del perfil propio** |
| --- | --- |
| **Descripción** | El cliente podrá consultar sus datos personales, fecha de nacimiento, contacto y estado pertinente, junto con accesos a sus turnos, historial y promociones. No se expondrán datos administrativos, credenciales ni información de otros clientes. *Origen: UC-18, UC-23; alcance solicitado.* |

| **RN-AC-16** | **Modificación del perfil** |
| --- | --- |
| **Descripción** | El cliente autenticado podrá modificar nombre, apellido, teléfono, fecha de nacimiento y correo electrónico siguiendo las validaciones de registro. Se verificará la disponibilidad de identificadores; la dirección y la modificación del DNI requieren una decisión previa de alcance/modelo. Los cambios inválidos no se guardarán. *Origen: UC-18, IRQ-01, UC Modificar cliente; adaptación al DER.* |

| **RN-AC-17** | **Cambio de correo y contraseña** |
| --- | --- |
| **Descripción** | Los cambios de correo y contraseña se tramitarán por Identity, con verificación de identidad y confirmación de nuevo correo cuando corresponda. Se conservará la coherencia de email, nombre de usuario y datos normalizados según la configuración del sistema. No se podrán cambiar roles ni estados desde la edición del perfil. *Origen: UC-18; propuesta de seguridad.* |

| **RN-AC-18** | **Conservación del historial** |
| --- | --- |
| **Descripción** | La edición del perfil y la vinculación de una cuenta no deberán cambiar el identificador del cliente ni alterar turnos, servicios, ventas, reseñas y promociones ya registrados. *Origen: UC Modificar cliente; reglas administrativas RN-CLI-2 y RN-CLI-4.* |

| **RN-AC-19** | **Baja voluntaria** |
| --- | --- |
| **Descripción** | El cliente autenticado podrá solicitar la baja de su cuenta, confirmar expresamente y verificar su contraseña actual. Se rechazará si tiene turnos activos (Reservado, Confirmado o En proceso, según estados vigentes). Si la operación falla se conservará el estado previo. *Origen: UC-19; informe módulo Clientes.* |

| **RN-AC-20** | **Baja lógica y cierre** |
| --- | --- |
| **Descripción** | La baja voluntaria cambiará el estado a inactivo, conservará los registros históricos e impedirá el acceso ordinario. Se registrarán fecha, motivo y origen de la baja de forma persistente y se cerrará la sesión. No se eliminarán físicamente clientes, usuarios ni sus relaciones. *Origen: UC-19; RN-CLI-3 y RN-CLI-4; propuesta de reconciliación con UC-21.* |

| **RN-AC-21** | **Restablecimiento voluntario** |
| --- | --- |
| **Descripción** | El cliente que solicitó voluntariamente la baja podrá recuperar su cuenta dentro de los 30 días desde la baja, tras validar credenciales y confirmar. Vencido el plazo se impedirá el restablecimiento autónomo; podrá intervenir el administrador según las reglas vigentes. No se creará una sesión ordinaria hasta completar la recuperación. *Origen: UC-19, UC-20, UC-21; conservación lógica propuesta.* |

| **RN-AC-22** | **Separación de baja e inhabilitación** |
| --- | --- |
| **Descripción** | No se permitirá restablecer autónomamente una cuenta dada de baja por el administrador o restringida por sanción. La distinción de origen, motivo y fecha deberá estar respaldada por datos persistentes verificables. Si el modelo no los contempla, esta función queda condicionada a decisión de modelo. *Origen: UC-21, UC-25, UC-26; propuesta de seguridad.* |

| **RN-AC-23** | **Recuperación de contraseña** |
| --- | --- |
| **Descripción** | El cliente podrá solicitar recuperación por correo. Se generará un token seguro de Identity con vigencia limitada y se enviará un enlace al correo asociado; se validará token y nueva contraseña, y se redirigirá al inicio de sesión. Los enlaces vencidos o inválidos deberán rechazarse. Se responderá de modo genérico sin revelar existencia de cuentas. La recuperación no reactivará cuentas ni levantará sanciones. *Origen: UC-22 Recuperar contraseña; propuesta de seguridad.* |

| **RN-AC-24** | **Envío real de correo** |
| --- | --- |
| **Descripción** | La recuperación de contraseña requerirá un proveedor de correo configurado y un mecanismo seguro para manejar credenciales. No se simulará el envío exitoso ni se expondrán tokens en vistas o registros. Sin configuración operativa, el flujo se declarará pendiente de validación. *Origen: UC-22 Recuperar contraseña; dependencia técnica propuesta.* |

### 3. Reserva de turnos

| **RN-AC-25** | **Reserva propia y anticipada** |
| --- | --- |
| **Descripción** | El cliente activo y habilitado podrá reservar un turno futuro asociado a su propio id_cliente. No podrá crear atenciones espontáneas, iniciar o finalizar turnos ni registrar cobros. Se conservará el flujo interno UC-02 para Administrador y Peluquero. *Origen: UC-12, UC-02, informe Turnos; propuesta de separación.* |

| **RN-AC-26** | **Clientes inhabilitados** |
| --- | --- |
| **Descripción** | El sistema rechazará una nueva reserva de un cliente cuya restricción de reserva esté vigente y registrará el intento. No se confundirá la sanción por inasistencias con una baja voluntaria. La creación automática de sanciones por umbral (UC-26) queda condicionada a decisión explícita y a un modelo que represente la restricción. *Origen: UC-11, UC-12, UC-26; alcance propuesto.* |

| **RN-AC-27** | **Alcance de acompañantes** |
| --- | --- |
| **Descripción** | El UC-12 prevé acompañantes y repetición de servicios por persona; el DER actual no representa participantes ni cantidad en TurnoDetalles. Para esta iteración se propone una reserva individual con uno o varios servicios compatibles, sin cantidades ni acompañantes. No se simularán reservas grupales mediante filas duplicadas, observaciones o datos de terceros. La funcionalidad grupal queda pendiente de decisión de modelo. *Origen: UC-12 pasos 2–5, UC-13; discrepancia con DER.* |

| **RN-AC-28** | **Consulta de servicios** |
| --- | --- |
| **Descripción** | Se mostrarán servicios activos con nombre, descripción, precio, duración estimada y disponibilidad. Podrán consultarse los profesionales habilitados para un servicio sin necesidad de seleccionarlo. Se informará por qué no se puede reservar, sin mostrar información interna sensible de inventario o personal. *Origen: IRQ-04, UC-12, alcance previo de formulario; informe Turnos.* |

| **RN-AC-29** | **Disponibilidad de insumos** |
| --- | --- |
| **Descripción** | Si el servicio requiere insumos, se verificará la receta ServicioInsumo, Cantidad_Estimada y disponibilidad de Insumo (envases físicos) pertenecientes a lotes válidos, con cantidad restante suficiente y sin vencimiento incompatible con la fecha del turno. Un servicio sin receta no se rechazará por falta de insumos. Las recetas legadas con consumo cero se tratarán conforme a la lógica existente y se documentarán, sin inventar consumos. *Origen: Informe Turnos e Inventario; DER; criterio de fecha propuesta a verificar.* |

| **RN-AC-30** | **Disponibilidad de equipamiento** |
| --- | --- |
| **Descripción** | El servicio que requiera equipamiento solo podrá reservarse cuando exista la cantidad necesaria disponible simultáneamente, según ServicioEquipamiento y reglas de TurnoService. Se considerarán los demás servicios de la reserva y turnos que compitan por el recurso. *Origen: Informe Turnos e Inventario; DER.* |

| **RN-AC-31** | **Profesionales habilitados** |
| --- | --- |
| **Descripción** | Cada servicio deberá contar con un peluquero activo habilitado mediante PeluqueroServicio. Se mostrarán los profesionales compatibles y el cliente elegirá las asignaciones admitidas por el motor de turnos existente. *Origen: UC-12, UC-02; DER.* |

| **RN-AC-32** | **Disponibilidad de agenda** |
| --- | --- |
| **Descripción** | Los horarios ofrecidos respetarán las agendas vigentes, HorarioSemanalDetalle, tipo de turno, ExcepcionHorario y reservas existentes. Se considerará la franja completa requerida y no solo la hora de inicio. El portal no modificará las agendas de los peluqueros directamente. *Origen: UC-12, UC-02; informe Turnos y Peluqueros.* |

| **RN-AC-33** | **Cálculo de duración** |
| --- | --- |
| **Descripción** | El servidor calculará la duración y el horario estimado de finalización usando los servicios y las asignaciones, según el mismo criterio vigente en TurnoService. El cliente no podrá acortar manualmente el tiempo requerido. Se rechazarán intervalos inválidos y fechas pasadas. *Origen: UC-02, UC-12, UC-13; adaptación propuesta.* |

| **RN-AC-34** | **Ausencia de superposiciones** |
| --- | --- |
| **Descripción** | No se reservarán intervalos incompatibles con otros turnos activos de los profesionales o recursos asignados. También se impedirá que el cliente tenga reservas personales simultáneas incompatibles, como regla propuesta. Se utilizará la semántica de intervalos y estados vigentes. *Origen: OBJ-01, UC-02, UC-13; propuesta de no solapamiento del cliente.* |

| **RN-AC-35** | **Cotización y confirmación** |
| --- | --- |
| **Descripción** | Antes de confirmar, se mostrarán fecha, hora inicial y final estimada, servicios, profesionales, subtotal, promociones seleccionadas, descuento y total estimado, así como observación opcional. El servidor calculará importes; los valores enviados por el navegador no serán autoridad. Si cambian precio o disponibilidad, se solicitará nueva confirmación. *Origen: UC-02, UC-12; propuesta de consistencia.* |

| **RN-AC-36** | **Reserva atómica y concurrente** |
| --- | --- |
| **Descripción** | Al confirmar, el sistema deberá revalidar disponibilidad, titularidad, estado del cliente, servicios, profesionales y promociones dentro de la operación de reserva. Se reutilizarán las transacciones y mecanismos de concurrencia existentes (incluido pg_advisory_xact_lock cuando corresponda). Si otra reserva ocupa la franja, no se guardarán datos parciales y se ofrecerá actualizar opciones. *Origen: UC-02, UC-12; informe Turnos.* |

| **RN-AC-37** | **Persistencia del turno** |
| --- | --- |
| **Descripción** | El turno online se registrará en Turno con estado inicial Reservado y las asignaciones en TurnoDetalles, respetando claves y relaciones existentes. Se actualizará la disponibilidad derivada de la reserva. Se aplicará la gestión de venta pendiente que corresponda al flujo existente, sin marcar pagos ficticios. *Origen: UC-12, DER, informe Turnos; estado inicial según implementación.* |

| **RN-AC-38** | **Consumo de insumos y venta** |
| --- | --- |
| **Descripción** | La consulta de disponibilidad y reserva no descontarán físicamente insumos. La finalización administrativa efectuará el consumo según FEFO/FIFO y la generación de VentaTurno/VentaDetalle conforme al motor existente. El cliente no podrá ejecutar esa finalización. La eventual reserva de stock para citas futuras requiere una decisión independiente. *Origen: UC-03; informe Inventario y Turnos.* |

| **RN-AC-39** | **Ausencia de cobro online ficticio** |
| --- | --- |
| **Descripción** | Si existe una seña o un pago asociado, se mostrará únicamente información persistida autorizada. No se simularán pagos, devoluciones ni comprobantes; no se incorporará pasarela de pagos sin definir el requisito y sus integraciones. *Origen: IRQ-03, IRQ-06 incompleto, DER VentaTurno; propuesta de alcance.* |

### 4. Gestión, calendario e historial de turnos

| **RN-AC-40** | **Calendario personal** |
| --- | --- |
| **Descripción** | El cliente podrá consultar sus turnos en calendario y listado, distinguiendo próximos, en curso y pasados por estados reales del sistema. No se mostrarán turnos de otros clientes ni calendarios internos completos. Se mostrarán mensajes adecuados si no hay registros. *Origen: UC-15, UC-23; alcance solicitado.* |

| **RN-AC-41** | **Detalle del turno propio** |
| --- | --- |
| **Descripción** | Se mostrarán fecha, horario, servicios, profesionales, duración, estado, importe estimado o definitivo según corresponda y observaciones autorizadas. La fecha de registro solo se mostrará si existe en el modelo; no se confundirá con la fecha de atención o de venta. *Origen: UC-15; DER; adaptación.* |

| **RN-AC-42** | **Historial de servicios** |
| --- | --- |
| **Descripción** | El cliente podrá consultar sus turnos y servicios solicitados en orden cronológico descendente, distinguiendo los efectivamente realizados de cancelados, ausentes o pendientes. Podrá acceder al detalle de cada turno. Se conservará la información histórica de las ventas y promociones. *Origen: UC-23; informe Clientes.* |

| **RN-AC-43** | **Estados que admiten cambios** |
| --- | --- |
| **Descripción** | El cliente podrá modificar o cancelar sus propias reservas futuras en estado Reservado. La posibilidad de operar sobre Confirmado y eventuales plazos mínimos deberán validarse con TurnoService y aprobarse; En proceso, concluido/atendido, ausente y cancelado no admiten edición ni cancelación por el cliente. *Origen: UC-13, UC-14; propuesta conservadora pendiente de ratificación.* |

| **RN-AC-44** | **Modificación de reserva** |
| --- | --- |
| **Descripción** | El cliente podrá cambiar fecha, horario, servicios y profesionales de una reserva editable, y deberá confirmar el nuevo resumen. Se recalcularán duración, importe, recursos y promociones; el turno que se modifica no se tratará como conflicto consigo mismo. No se eliminará ni perderá la reserva original si el cambio falla. *Origen: UC-13; informe Turnos; propuesta de atomicidad.* |

| **RN-AC-45** | **Cancelación de reserva** |
| --- | --- |
| **Descripción** | La cancelación requerirá confirmación expresa. Se conservará el turno con estado Cancelado, se liberará la disponibilidad de profesionales y recursos y se actualizarán los registros vinculados según reglas vigentes. Si no se confirma o hay error, se mantiene la reserva original. *Origen: UC-14, UC-05; informe Turnos.* |

| **RN-AC-46** | **Información de cancelación** |
| --- | --- |
| **Descripción** | La cancelación se reflejará inmediatamente en el portal y en la agenda interna correspondiente. Se deberá informar a los actores según UC-14; el canal de notificación externa requiere definición e infraestructura y no se dará por implementado si no existe. No se ejecutará PA-1. *Origen: UC-14, UC-09; alcance solicitado.* |

| **RN-AC-47** | **Cambios de estado operativos** |
| --- | --- |
| **Descripción** | El cliente no podrá marcar un turno como atendido, ausente, en proceso o finalizado, ni cambiar el estado de venta. Tales operaciones conservarán la autorización administrativa y profesional existente. *Origen: UC-03, UC-13, UC-14; propuesta de separación.* |

### 5. Promociones y beneficios

| **RN-AC-48** | **Consulta de promociones** |
| --- | --- |
| **Descripción** | El cliente podrá consultar promociones generales que le resulten disponibles y beneficios individuales asignados mediante ClientePromocion. Se mostrará descripción, servicios incluidos, tipo y valor de descuento, vigencia y estado de elegibilidad, sin acceso a promociones privadas de otros clientes. *Origen: IRQ-04, DER, informe Servicios y Promociones; alcance solicitado.* |

| **RN-AC-49** | **Elegibilidad de promociones** |
| --- | --- |
| **Descripción** | El servidor verificará estado activo, vigencia respecto de la fecha de atención, servicios requeridos mediante PromoServicio y condiciones vigentes del beneficio. Las promociones asignadas solo podrán ser usadas por el cliente correspondiente; no basta que el identificador exista. *Origen: UC-02 paso 7, DER, informe Servicios y Promociones.* |

| **RN-AC-50** | **Integridad de los packs** |
| --- | --- |
| **Descripción** | Una promoción que abarque varios servicios solo se aplicará si la reserva incluye todos los servicios requeridos. Una promoción individual podrá aplicarse cuando corresponda a su servicio. No se ofrecerá un descuento parcial por contratar solo parte de un pack ni se introducirá un modo de aplicación no aprobado. *Origen: UC-02 paso 7; decisión previa de negocio.* |

| **RN-AC-51** | **Selección voluntaria y cálculo** |
| --- | --- |
| **Descripción** | El cliente podrá seleccionar o retirar una promoción elegible antes de confirmar; se actualizará el resumen con el descuento fijo o porcentual calculado en servidor por PromocionService. El total no podrá ser negativo. No se inventarán combinaciones, acumulación o prioridades; se respetarán las reglas actuales y se documentarán las no definidas. *Origen: Informe Servicios y Promociones; alcance solicitado; propuesta de selección.* |

| **RN-AC-52** | **Trazabilidad y uso de beneficios** |
| --- | --- |
| **Descripción** | Se conservará la asociación aplicable entre ClientePromocion y Turno, según su semántica vigente, y el descuento de VentaTurno. Se evitará el uso simultáneo o repetido de un beneficio individual de un solo uso cuando corresponda. Se verificará si el modelo registra de forma suficiente las promociones generales aplicadas; no se inferirá el identificador desde el importe. *Origen: DER, informe Promociones; propuesta de integridad.* |

| **RN-AC-53** | **Promociones ante modificación o cancelación** |
| --- | --- |
| **Descripción** | Si cambia la fecha, servicios o profesionales, se revalidará la promoción seleccionada. En caso de incompatibilidad se informará el nuevo importe antes de confirmar. Al cancelar, se aplicará la política vigente de liberación o consumo de beneficios y se evitará duplicar descuentos; si no hay política definida, se requerirá decisión antes de implementar esa transición. *Origen: UC-13, UC-14, DER; propuesta.* |

| **RN-AC-54** | **Conservación de importes históricos** |
| --- | --- |
| **Descripción** | Los turnos atendidos y las ventas ya registradas deberán conservar sus precios y descuentos definitivos, aunque se modifique o venza una promoción después. Se distinguirá la cotización de la reserva del importe efectivamente cobrado. *Origen: DER VentaTurno y VentaDetalle; propuesta de consistencia.* |

### 6. Reseñas

| **RN-AC-55** | **Elegibilidad para reseñar** |
| --- | --- |
| **Descripción** | Solo un cliente autenticado podrá reseñar un turno propio efectivamente atendido y completado. No podrá reseñar turnos pendientes, ausentes o cancelados. El UC-16 exige que sea reciente, pero no establece plazo; se deberá aprobar el límite antes de restringir por antigüedad. *Origen: UC-16; DER.* |

| **RN-AC-56** | **Una reseña por turno** |
| --- | --- |
| **Descripción** | Cada turno podrá tener como máximo una reseña. Se verificará titularidad y ausencia de reseña previa en servidor y se protegerá la unicidad frente a solicitudes simultáneas. No se crearán reseñas por cada servicio o peluquero sin aprobar un cambio de modelo. *Origen: UC-16; DER Reseña 0..1 por Turno; propuesta de concurrencia.* |

| **RN-AC-57** | **Datos de la reseña** |
| --- | --- |
| **Descripción** | La calificación será obligatoria, entera de 1 a 5 estrellas como criterio propuesto a ratificar. El comentario será opcional y se validará conforme a las restricciones reales del modelo; se mostrará de manera segura sin interpretar HTML del usuario. *Origen: UC-16 paso 3 (ejemplo 1–5); DER.* |

| **RN-AC-58** | **Asociación y consulta de reseña** |
| --- | --- |
| **Descripción** | La reseña se vinculará al Turno; el cliente y los peluqueros se obtendrán por Turno y TurnoDetalles. Una reseña expresa la experiencia general del turno, incluso si participaron varios profesionales. El cliente podrá consultar su reseña registrada; edición, eliminación y publicación pública no quedan autorizadas por este alcance. *Origen: UC-16; DER; propuesta de reconciliación.* |

| **RN-AC-59** | **Confirmación y persistencia de reseña** |
| --- | --- |
| **Descripción** | El sistema validará los datos antes de guardar, registrará la operación y confirmará el éxito solo tras persistir. Si existe error o duplicidad no se guardará una segunda reseña ni se perderán los datos del formulario innecesariamente. *Origen: UC-16; OBJ-09; propuesta.* |

### 7. Bases para futuras automatizaciones (no ejecutar en esta iteración)

| **RN-AC-60** | **Base para PA-1** |
| --- | --- |
| **Descripción** | La cancelación deberá conservar los datos del turno, profesional, servicios y horario liberado, con trazabilidad suficiente para una futura oferta. No se generarán ofertas, reasignaciones ni envíos automáticos. La preferencia de recibir avisos por cancelación y su almacenamiento deberán definirse antes de PA-1. *Origen: UC-09, UC-14; alcance solicitado.* |

| **RN-AC-61** | **Base para PA-2** |
| --- | --- |
| **Descripción** | Se conservará el historial de atenciones reales, fecha, servicios, profesionales y horario como base de futuras recomendaciones. El UC-27 contempla preferencias opcionales de servicios durante el registro; el DER no muestra relación para preferencias. Su persistencia y las preferencias de notificación requieren aprobación de modelo. No se ejecutarán recomendaciones ni se crearán turnos sugeridos automáticamente. *Origen: UC-10, UC-27, IRQ-01; alcance solicitado.* |

| **RN-AC-62** | **Base para PA-3** |
| --- | --- |
| **Descripción** | Se conservarán fechas de nacimiento válidas, historial de atención y relaciones de promociones individuales, incluido anio_beneficio y fecha_asignacion. Se verificará si existe fecha de alta o antigüedad fiable. No se generarán promociones de cumpleaños automáticamente, ni se enviarán avisos, ni se duplicará el beneficio anual. *Origen: UC Generar promoción ante cumpleaños; DER; alcance solicitado.* |

| **RN-AC-63** | **Inhabilitación por ausencias** |
| --- | --- |
| **Descripción** | Se conservarán estados de ausencia e historial para evaluar el futuro UC-26. No se incorporará un proceso automático adicional ni un umbral inventado sin autorización; una restricción ya existente deberá respetarse. *Origen: UC-26; propuesta de alcance.* |

### 8. Integridad transversal y auditoría

| **RN-AC-64** | **Auditoría de operaciones** |
| --- | --- |
| **Descripción** | Se registrarán alta de cuenta, inicio y cierre de sesión, cambios de perfil, baja/restablecimiento, reservas, modificaciones, cancelaciones, selección efectiva de beneficios, reseñas e intentos de reserva rechazados conforme al servicio de auditoría vigente. Se identificarán usuario, fecha/hora, acción, entidad y resultado, sin contraseñas ni tokens. *Origen: IRQ-07, OBJ-09, UC-17 a UC-23, UC-11; informe.* |

| **RN-AC-65** | **Consistencia entre canales** |
| --- | --- |
| **Descripción** | Las reservas online y administrativas utilizarán las mismas entidades, validaciones de disponibilidad y reglas de negocio. Una reserva confirmada por un canal deberá afectar inmediatamente la disponibilidad del otro. No se duplicarán catálogos, agendas, ventas o motores de turnos. *Origen: OBJ-01, UC-02, UC-12; propuesta de arquitectura.* |

| **RN-AC-66** | **Protección de administración** |
| --- | --- |
| **Descripción** | Las operaciones internas de clientes, peluqueros, inventario, servicios, promociones y turnos requerirán políticas específicas según los roles y permisos definidos. Las consultas públicas o del cliente utilizarán proyecciones de solo lectura y datos autorizados. En particular se corregirán los [Authorize] genéricos de ServiciosController y PromocionesController. *Origen: OBJ-07, informe P-02; propuesta de seguridad.* |

| **RN-AC-67** | **Conservación de integridad ante errores** |
| --- | --- |
| **Descripción** | Si falla una operación que afecta varios registros, deberán revertirse los cambios relacionados y evitarse estados parciales, dobles reservas o beneficios duplicados. Se informará un error comprensible sin divulgar detalles internos. *Origen: UC-17, UC-18, UC-19, UC-13 y UC-16; propuesta de integridad.* |

## Decisiones de negocio y consideraciones para la implementación

### 1. Reservas individuales de turnos

Cada turno deberá estar asociado obligatoriamente a uno y solo un cliente. No se contemplarán reservas grupales, reservas con acompañantes ni la incorporación de múltiples clientes dentro de un mismo turno.

Un cliente podrá solicitar uno o varios servicios y estos podrán ser realizados por uno o más peluqueros, siempre que se cumplan las condiciones de disponibilidad correspondientes.

Se deberán ignorar las referencias del documento de requisitos que contemplen acompañantes, cantidad de personas o repetición de servicios en función de múltiples participantes (esto no quiere decir que ignores el documento, quiere decir que NO IMPLEMENTES LA ASOCIACIÓN DE MAS DE UN CLIENTE A LA RESERVA Y CONCLUSIÓN DE TURNO). 

No se realizarán modificaciones en el modelo de datos para contemplar reservas grupales.

### 2. Datos personales, registro e identificación de clientes

El DNI, número de teléfono, correo electrónico, nombre, apellido y fecha de nacimiento serán datos obligatorios para aquellos clientes que deseen registrarse como usuarios del sistema web y acceder al portal de autogestión de clientes.

Para los clientes registrados presencialmente que no posean una cuenta web, se mantendrán las reglas de negocio existentes respecto a la obligatoriedad de sus datos personales.

El DNI y el correo electrónico deberán ser únicos, mientras que se permitirá que diferentes clientes compartan un mismo número de teléfono, respetando la lógica de negocio implementada en el módulo de administración de clientes.

Cuando un cliente registrado presencialmente decida crear una cuenta web, se deberá procurar vincular dicha cuenta con su perfil existente, conservando su identificador, historial de turnos, servicios, ventas y promociones.

La vinculación requerirá una verificación segura de identidad. No se deberá otorgar acceso a un perfil existente únicamente por coincidencia de DNI o número de teléfono. Cuando no sea posible verificar la titularidad mediante un medio previamente validado, la vinculación deberá ser gestionada por el administrador.

No se incorporará el atributo dirección al modelo de datos en esta implementación.

### 3. Gestión del ciclo de vida de cuentas mediante auditoría

Se utilizará la entidad `Auditoria` para almacenar y recuperar la información relacionada con las altas, bajas, restablecimientos y reactivaciones de cuentas de clientes, sin incorporar nuevos atributos o entidades al modelo de datos.

El atributo `Usuario.estado` representará el estado actual de la cuenta, mientras que los registros de auditoría permitirán determinar la fecha, origen, motivo e historial de las operaciones realizadas.

Se deberán contemplar tipos de acción estandarizados, tales como:

- `AltaClientePresencial`.
    
- `AltaClienteUsuario`.
    
- `BajaClienteVoluntaria`.
    
- `BajaClienteAdministrativa`.
    
- `RestablecimientoClienteVoluntario`.
    
- `ReactivacionClienteAdministrativa`.
    

Los nombres definitivos deberán ajustarse a las convenciones existentes en el código.

El atributo `id_usuario` de `Auditoria` continuará identificando al responsable de la operación. El atributo `descripcion` almacenará información estructurada, preferentemente mediante JSON serializado como texto, que permita identificar al usuario y cliente afectados, el motivo y los cambios de estado realizados. Se evitará depender de interpretaciones de texto libre para aplicar reglas de negocio.

Para restablecer una cuenta, el sistema deberá:

1. Validar las credenciales del cliente sin iniciar todavía una sesión autenticada.
    
2. Verificar que la cuenta se encuentre inactiva.
    
3. Recuperar el último evento exitoso relacionado con el cambio de estado o la desactivación de la cuenta.
    
4. Comprobar que dicho evento corresponda a una baja voluntaria y no a una baja administrativa.
    
5. Verificar que no haya transcurrido el plazo de restablecimiento, parametrizado inicialmente en 30 días mediante `appsettings.json`.
    
6. Solicitar la confirmación del cliente.
    
7. Cambiar el estado de la cuenta a activo, registrar la operación en auditoría e iniciar sesión después de confirmar la persistencia de los cambios.
    

El plazo informado al cliente al momento de solicitar la baja podrá conservarse dentro de la descripción estructurada de la auditoría, evitando que modificaciones posteriores del parámetro alteren retroactivamente sus condiciones de restablecimiento.

Cuando no exista información de auditoría suficiente o confiable, haya vencido el plazo establecido o la baja tenga origen administrativo, no se permitirá la autorreactivación. El cliente deberá recurrir al administrador.

Los cambios de estado y sus correspondientes registros de auditoría deberán ejecutarse dentro de una misma transacción, contemplando concurrencia, invalidación de sesiones, protección de los registros históricos y conservación de la integridad de los datos.

La antigüedad se determinará mediante la fecha y hora del primer evento exitoso de alta, diferenciando la antigüedad como cliente presencial de la antigüedad como usuario web. Si no existe información histórica confiable, la antigüedad se considerará desconocida, sin generar fechas ficticias.

La restricción por inasistencias queda fuera del alcance actual. En una futura implementación se podrá evaluar el uso de eventos como `InhabilitacionReservaCliente` y `HabilitacionReservaCliente`, permitiendo restringir las reservas sin impedir necesariamente el acceso al portal.

Antes de implementar esta solución, se deberá verificar que los tipos de datos, restricciones y capacidad de almacenamiento de los atributos existentes en `Auditoria` permitan utilizar estas convenciones sin modificar el esquema de PostgreSQL.

### 4. Modificación, cancelación de turnos, señas y pagos

La modificación y cancelación de turnos por parte de los clientes deberán respetar los estados, validaciones y restricciones actualmente implementados en el módulo de Turnos, reutilizando la lógica de negocio existente.

Únicamente se permitirá gestionar turnos propios, futuros y cuyo estado admita la operación solicitada. No se permitirá modificar ni cancelar turnos en proceso, concluidos, cancelados o registrados como ausentes.

La definición de plazos mínimos de anticipación, restricciones especiales para turnos confirmados, penalizaciones por cancelaciones tardías y demás condiciones comerciales específicas se abordará en una implementación posterior.

No se deberán incorporar señas, pagos anticipados, pasarelas de pago, devoluciones monetarias, penalizaciones económicas ni nuevas reglas de cobro.

Se conservará la lógica existente relacionada con `VentaTurno` y `VentaDetalle`, sin alterar el proceso administrativo de finalización y cobro de turnos.

### 5. Gestión de reseñas de clientes

El cliente podrá realizar una reseña exclusivamente sobre un turno propio que haya sido efectivamente atendido y concluido.

Se establecen las siguientes condiciones:

- Se permitirá una única reseña por turno.
    
- La calificación será obligatoria y estará comprendida entre 1 y 5 estrellas.
    
- El comentario será opcional y tendrá una longitud máxima propuesta de 500 caracteres, sujeta a la capacidad del atributo existente.
    
- El plazo para realizar una reseña será de 30 días posteriores a la finalización del turno, configurable mediante `appsettings.json`.
    
- No se permitirá reseñar turnos reservados, confirmados, cancelados, en proceso o ausentes.
    
- No se permitirá modificar ni eliminar reseñas desde la autogestión en esta primera implementación.
    

La fecha de finalización deberá obtenerse de los datos persistidos o de una auditoría confiable de finalización. Si esta información no se encuentra disponible, se deberá informar la limitación y no inventar fechas.

La reseña representará la experiencia general del cliente respecto al turno, incluyendo los servicios y profesionales que participaron en él.

No se implementarán reseñas individuales por servicio o peluquero. Se reutilizará la entidad `Reseña` existente y las relaciones de `TurnoDetalles` para identificar los profesionales involucrados.

Se deberá garantizar que no se generen reseñas duplicadas, incluso ante solicitudes concurrentes.

### 6. Preferencias de clientes y procesos automatizados

No se implementarán funcionalidades destinadas a registrar preferencias explícitas de los clientes, tales como servicios favoritos, peluqueros preferidos, horarios habituales o preferencias para recibir recomendaciones y ofertas de turnos.

Se deberá excluir el UC-27 «Seleccionar preferencias de servicios» del alcance de esta implementación.

Tampoco se crearán entidades, atributos, formularios o configuraciones destinados a almacenar dichas preferencias.

Para futuras implementaciones, los patrones de comportamiento podrán obtenerse mediante el análisis de información histórica, considerando:

- Servicios efectivamente realizados.
    
- Frecuencia de atención.
    
- Fecha del último turno concluido.
    
- Peluqueros que atendieron al cliente.
    
- Historial de cancelaciones e inasistencias.
    
- Fecha de nacimiento y antigüedad.
    
- Historial de promociones asignadas y utilizadas.
    

No se implementarán los procesos automatizados PA-1, PA-2 y PA-3, ni la inhabilitación automática por inasistencias.

Únicamente se deberá garantizar que la información necesaria para su futura implementación permanezca disponible, íntegra y correctamente relacionada.

### 7. Aplicación y trazabilidad de promociones y beneficios

Se deberá reutilizar el módulo de promociones existente, particularmente `PromocionService` y las entidades `Promocion`, `PromoServicio` y `ClientePromocion`.

El cliente podrá consultar promociones generales y beneficios personalizados que le correspondan, y seleccionar una promoción elegible durante la reserva de un turno.

Se establecen las siguientes reglas:

- La promoción deberá encontrarse activa y vigente para la fecha de realización del turno.
    
- El turno deberá incluir la totalidad de los servicios requeridos por la promoción.
    
- El descuento se aplicará exclusivamente sobre los servicios incluidos en la promoción.
    
- No se permitirá la aplicación parcial de promociones compuestas por múltiples servicios.
    
- El importe final nunca podrá ser negativo.
    
- No se permitirá acumular múltiples promociones en un mismo turno. El cliente deberá seleccionar una de las promociones elegibles o continuar sin aplicar ninguna.
    

Los precios, descuentos e importes deberán calcularse y validarse en el servidor, sin confiar exclusivamente en los valores enviados desde la interfaz.

Cuando se modifique un turno, se deberá reevaluar la elegibilidad de la promoción seleccionada e informar al cliente si deja de cumplir sus condiciones.

Respecto a los beneficios individuales, se deberá procurar respetar las siguientes transiciones conceptuales:

- Disponible: beneficio que todavía puede utilizarse.
    
- Asociado: beneficio vinculado a un turno activo.
    
- Utilizado: beneficio aplicado a un turno efectivamente concluido.
    
- Vencido: beneficio cuyo período de vigencia ha finalizado.
    

Ante la cancelación de un turno, el beneficio individual asociado podrá volver a estar disponible siempre que continúe vigente y no haya sido consumido.

Estas transiciones deberán adaptarse a los estados y relaciones realmente existentes en el código, evitando introducir estados duplicados o incompatibles.

Se deberá verificar si la promoción aplicada, los importes cotizados y los descuentos quedan identificados de manera persistente mediante el modelo actual. Si fuera necesario, se podrá complementar su trazabilidad mediante registros estructurados en `Auditoria`, sin reemplazar los registros comerciales existentes.

No se deberán modificar automáticamente las entidades de dominio si el modelo presenta limitaciones. Las inconsistencias detectadas deberán documentarse antes de adoptar una solución que afecte la persistencia.

### 8. Correo electrónico, registro y notificaciones

Se utilizará ASP.NET Core Identity como mecanismo centralizado de autenticación, registro, validación de correo electrónico y recuperación de contraseña.

El autorregistro público estará destinado exclusivamente a usuarios con rol Cliente. La creación de la cuenta deberá garantizar la consistencia entre `Usuario`, `Cliente` y la asignación correspondiente del rol en Identity.

Se deberá verificar la titularidad del correo electrónico mediante un enlace de confirmación antes de habilitar el acceso al portal de autogestión.

Para el envío de correos electrónicos, se propone utilizar inicialmente un servicio SMTP configurable, evitando depender de un proveedor específico y permitiendo su sustitución posteriormente.

Las credenciales del servicio de correo deberán almacenarse mediante variables de entorno, User Secrets u otros mecanismos seguros. No deberán incluirse contraseñas ni credenciales directamente en el código fuente o en archivos versionados.

En esta implementación, el envío de correos estará limitado principalmente a:

- Confirmación de correo electrónico.
    
- Recuperación de contraseña.
    
- Validaciones de seguridad relacionadas con la cuenta, cuando corresponda.
    

Los enlaces de confirmación y recuperación deberán utilizar los mecanismos seguros de Identity, con tokens de vigencia limitada e invalidación cuando corresponda.

Las confirmaciones ordinarias de reserva, modificación, cancelación de turnos, cambios de perfil y otras operaciones podrán comunicarse mediante mensajes dentro de la aplicación.

No se deberá informar que se ha enviado un correo electrónico cuando únicamente se haya mostrado una confirmación en pantalla o cuando el servicio de correo no se encuentre operativo.

No se implementarán notificaciones automáticas de recomendaciones, recordatorios, reasignaciones, promociones por cumpleaños ni integraciones con WhatsApp, SMS o notificaciones push.

Si no existe un proveedor de correo configurado, se deberá informar esta limitación y preparar la integración sin simular envíos exitosos ni deshabilitar las verificaciones de seguridad en producción.

### 9. Consistencia técnica, modelo de datos y validación

Antes de implementar la autogestión de clientes, se deberá realizar una auditoría del código fuente, del modelo de datos y de las funcionalidades existentes.

La revisión deberá contemplar especialmente:

- `TurnoService.cs`.
    
- `ClienteService.cs`.
    
- `PromocionService.cs`.
    
- `InventarioService.cs`.
    
- `PeluqueroService.cs`.
    
- `AgendaPeluqueroService.cs`.
    
- `AuditoriaService.cs`.
    
- `ApplicationDbContext.cs`.
    
- `Program.cs`.
    
- Modelos y ViewModels relacionados.
    
- Controladores y políticas de autorización.
    
- Archivos de ASP.NET Core Identity.
    
- Migraciones y ModelSnapshot de Entity Framework Core.
    
- Pruebas existentes en `HairApp.Tests/`.
    

Se deberán verificar los nombres reales de atributos, entidades, relaciones, claves primarias, claves foráneas, estados, tipos de datos, métodos y reglas de negocio implementadas.

La implementación deberá reutilizar la arquitectura MVC, los servicios existentes y las validaciones de disponibilidad, inventario, promociones, agendas y concurrencia.

Las vistas y controladores destinados a la autogestión deberán contar con mecanismos de autorización específicos que garanticen que cada cliente únicamente pueda consultar y gestionar sus propios datos.

Se deberá preservar el funcionamiento de los módulos administrativos y profesionales existentes.

No se crearán nuevas entidades ni se modificarán las tablas, relaciones o atributos persistentes del modelo de datos como parte de esta implementación sin autorización expresa.

Cuando se detecten inconsistencias entre el documento de requisitos, las reglas de negocio, el DER y el código, se deberán documentar las diferencias y priorizar las decisiones de negocio actualizadas, sin introducir modificaciones estructurales injustificadas.

Se deberán utilizar las skills de Antigravity correspondientes al análisis, auditoría, implementación y validación.

Finalmente, se deberá ejecutar la compilación del proyecto y las pruebas automatizadas en un entorno seguro, incorporando pruebas específicas para el registro, autenticación, autorización, titularidad de datos, reservas, promociones, reseñas, bajas y restablecimientos de cuentas.

No se autoriza la ejecución de operaciones destructivas, eliminación de información histórica, modificación directa de datos comerciales ni generación o aplicación de migraciones sin aprobación expresa.umentación no autoriza cambios destructivos de base de datos.



## Criterios de aceptación técnicos (complementarios, no nuevas reglas de negocio)

- Mantener MVC, servicios, ViewModels, Identity y políticas existentes; separar la interfaz de autogestión de la administración sin duplicar lógica.
- Ejecutar pruebas xUnit de registro completo y rollback, titularidad e IDOR, acceso indebido a endpoints internos, cliente presencial y duplicidad, baja/restablecimiento y recuperación, reservas concurrentes y disponibilidad de recursos, modificación/cancelación, promociones no elegibles y reseñas duplicadas.
- Ejecutar `dotnet build` y `dotnet test` en entorno autorizado, documentar resultados y fallos previos; verificar migraciones y esquema PostgreSQL por separado. No usar la base real para pruebas destructivas ni aplicar migraciones sin aprobación.
- Informar reglas implementadas, condicionadas y pendientes por ID. No activar los PA ni declarar terminados flujos cuya infraestructura no se haya verificado.




