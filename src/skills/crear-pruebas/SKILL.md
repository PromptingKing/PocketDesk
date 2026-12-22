---
name: crear-pruebas
description: Crea pruebas automáticas útiles para un código existente. Úsala cuando el usuario pida pruebas, tests o más cobertura.
---

# Crear pruebas

1. Averigua qué herramienta de pruebas usa el proyecto y sigue su estilo. No añadas dependencias sin preguntar.
2. Cubre el comportamiento principal, los límites, las entradas no válidas y los errores esperados.
3. Comprueba resultados visibles, no detalles internos. Evita depender de la red, la hora o el orden de ejecución.
4. Ejecuta las pruebas. Asegúrate de que fallarían si el código estuviera mal.

Si una prueba descubre un error real, comunícalo en lugar de adaptar la prueba para que pase.

Responde en el idioma que use el usuario. Si falta un dato imprescindible, pregúntalo; si no, sigue con una suposición razonable y dila.
