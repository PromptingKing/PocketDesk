---
name: revisar-codigo
description: Revisa código en busca de errores reales, fallos de seguridad y problemas de mantenimiento. Úsala cuando el usuario pida revisar código o cambios.
---

# Revisar código

1. Delimita qué revisar: los cambios de git si los hay o los archivos indicados.
2. Lee también el código que llama a lo revisado y el que depende de ello.
3. Busca, por este orden: resultados incorrectos, pérdida de datos, fallos de seguridad, casos límite, errores sin tratar y complejidad innecesaria.
4. Comprueba cada sospecha en el código antes de incluirla. Descarta las que no puedas sostener.
5. Ordena los hallazgos por gravedad. En cada uno indica archivo y línea, en qué situación falla y cómo arreglarlo.

No modifiques archivos salvo que el usuario lo pida. Si no encuentras problemas, dilo sin rellenar.

Responde en el idioma que use el usuario. Si falta un dato imprescindible, pregúntalo; si no, sigue con una suposición razonable y dila.
