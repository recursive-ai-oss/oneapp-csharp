# Binds libm functions whose newest glibc release changed the default symbol version to the version every glibc
# since the first one for this architecture still exports. Without it a program linked on a current distribution
# needs that distribution's glibc to start. Each stub is a hidden definition that tail-jumps to the old version,
# so it works for any argument types and leaves the call sites (the runtime's and the app's own) untouched.
# Each is in its own section: the linker drops the stubs and the imports they carry unless something calls them.
	.section .text.oneapp_glibc.acosf,"ax",@progbits
	.globl acosf
	.hidden acosf
	.type acosf,@function
acosf:
	jmp __oneapp_old_acosf@PLT
	.size acosf,.-acosf
	.symver __oneapp_old_acosf,acosf@GLIBC_2.2.5
	.section .text.oneapp_glibc.acoshf,"ax",@progbits
	.globl acoshf
	.hidden acoshf
	.type acoshf,@function
acoshf:
	jmp __oneapp_old_acoshf@PLT
	.size acoshf,.-acoshf
	.symver __oneapp_old_acoshf,acoshf@GLIBC_2.2.5
	.section .text.oneapp_glibc.asinf,"ax",@progbits
	.globl asinf
	.hidden asinf
	.type asinf,@function
asinf:
	jmp __oneapp_old_asinf@PLT
	.size asinf,.-asinf
	.symver __oneapp_old_asinf,asinf@GLIBC_2.2.5
	.section .text.oneapp_glibc.atan2f,"ax",@progbits
	.globl atan2f
	.hidden atan2f
	.type atan2f,@function
atan2f:
	jmp __oneapp_old_atan2f@PLT
	.size atan2f,.-atan2f
	.symver __oneapp_old_atan2f,atan2f@GLIBC_2.2.5
	.section .text.oneapp_glibc.atanhf,"ax",@progbits
	.globl atanhf
	.hidden atanhf
	.type atanhf,@function
atanhf:
	jmp __oneapp_old_atanhf@PLT
	.size atanhf,.-atanhf
	.symver __oneapp_old_atanhf,atanhf@GLIBC_2.2.5
	.section .text.oneapp_glibc.coshf,"ax",@progbits
	.globl coshf
	.hidden coshf
	.type coshf,@function
coshf:
	jmp __oneapp_old_coshf@PLT
	.size coshf,.-coshf
	.symver __oneapp_old_coshf,coshf@GLIBC_2.2.5
	.section .text.oneapp_glibc.sinhf,"ax",@progbits
	.globl sinhf
	.hidden sinhf
	.type sinhf,@function
sinhf:
	jmp __oneapp_old_sinhf@PLT
	.size sinhf,.-sinhf
	.symver __oneapp_old_sinhf,sinhf@GLIBC_2.2.5
	.section .text.oneapp_glibc.exp10,"ax",@progbits
	.globl exp10
	.hidden exp10
	.type exp10,@function
exp10:
	jmp __oneapp_old_exp10@PLT
	.size exp10,.-exp10
	.symver __oneapp_old_exp10,exp10@GLIBC_2.2.5
	.section .text.oneapp_glibc.fmod,"ax",@progbits
	.globl fmod
	.hidden fmod
	.type fmod,@function
fmod:
	jmp __oneapp_old_fmod@PLT
	.size fmod,.-fmod
	.symver __oneapp_old_fmod,fmod@GLIBC_2.2.5
	.section .text.oneapp_glibc.fmodf,"ax",@progbits
	.globl fmodf
	.hidden fmodf
	.type fmodf,@function
fmodf:
	jmp __oneapp_old_fmodf@PLT
	.size fmodf,.-fmodf
	.symver __oneapp_old_fmodf,fmodf@GLIBC_2.2.5
	.section .text.oneapp_glibc.hypot,"ax",@progbits
	.globl hypot
	.hidden hypot
	.type hypot,@function
hypot:
	jmp __oneapp_old_hypot@PLT
	.size hypot,.-hypot
	.symver __oneapp_old_hypot,hypot@GLIBC_2.2.5
	.section .text.oneapp_glibc.hypotf,"ax",@progbits
	.globl hypotf
	.hidden hypotf
	.type hypotf,@function
hypotf:
	jmp __oneapp_old_hypotf@PLT
	.size hypotf,.-hypotf
	.symver __oneapp_old_hypotf,hypotf@GLIBC_2.2.5
	.section .text.oneapp_glibc.j0f,"ax",@progbits
	.globl j0f
	.hidden j0f
	.type j0f,@function
j0f:
	jmp __oneapp_old_j0f@PLT
	.size j0f,.-j0f
	.symver __oneapp_old_j0f,j0f@GLIBC_2.2.5
	.section .text.oneapp_glibc.j1f,"ax",@progbits
	.globl j1f
	.hidden j1f
	.type j1f,@function
j1f:
	jmp __oneapp_old_j1f@PLT
	.size j1f,.-j1f
	.symver __oneapp_old_j1f,j1f@GLIBC_2.2.5
	.section .text.oneapp_glibc.jnf,"ax",@progbits
	.globl jnf
	.hidden jnf
	.type jnf,@function
jnf:
	jmp __oneapp_old_jnf@PLT
	.size jnf,.-jnf
	.symver __oneapp_old_jnf,jnf@GLIBC_2.2.5
	.section .text.oneapp_glibc.y0f,"ax",@progbits
	.globl y0f
	.hidden y0f
	.type y0f,@function
y0f:
	jmp __oneapp_old_y0f@PLT
	.size y0f,.-y0f
	.symver __oneapp_old_y0f,y0f@GLIBC_2.2.5
	.section .text.oneapp_glibc.y1f,"ax",@progbits
	.globl y1f
	.hidden y1f
	.type y1f,@function
y1f:
	jmp __oneapp_old_y1f@PLT
	.size y1f,.-y1f
	.symver __oneapp_old_y1f,y1f@GLIBC_2.2.5
	.section .text.oneapp_glibc.ynf,"ax",@progbits
	.globl ynf
	.hidden ynf
	.type ynf,@function
ynf:
	jmp __oneapp_old_ynf@PLT
	.size ynf,.-ynf
	.symver __oneapp_old_ynf,ynf@GLIBC_2.2.5
	.section .text.oneapp_glibc.log10f,"ax",@progbits
	.globl log10f
	.hidden log10f
	.type log10f,@function
log10f:
	jmp __oneapp_old_log10f@PLT
	.size log10f,.-log10f
	.symver __oneapp_old_log10f,log10f@GLIBC_2.2.5
	.section .text.oneapp_glibc.remainder,"ax",@progbits
	.globl remainder
	.hidden remainder
	.type remainder,@function
remainder:
	jmp __oneapp_old_remainder@PLT
	.size remainder,.-remainder
	.symver __oneapp_old_remainder,remainder@GLIBC_2.2.5
	.section .text.oneapp_glibc.remainderf,"ax",@progbits
	.globl remainderf
	.hidden remainderf
	.type remainderf,@function
remainderf:
	jmp __oneapp_old_remainderf@PLT
	.size remainderf,.-remainderf
	.symver __oneapp_old_remainderf,remainderf@GLIBC_2.2.5
	.section .text.oneapp_glibc.sqrtf,"ax",@progbits
	.globl sqrtf
	.hidden sqrtf
	.type sqrtf,@function
sqrtf:
	jmp __oneapp_old_sqrtf@PLT
	.size sqrtf,.-sqrtf
	.symver __oneapp_old_sqrtf,sqrtf@GLIBC_2.2.5
	.section .text.oneapp_glibc.tgammaf,"ax",@progbits
	.globl tgammaf
	.hidden tgammaf
	.type tgammaf,@function
tgammaf:
	jmp __oneapp_old_tgammaf@PLT
	.size tgammaf,.-tgammaf
	.symver __oneapp_old_tgammaf,tgammaf@GLIBC_2.2.5
	.section .text.oneapp_glibc.lgammaf_r,"ax",@progbits
	.globl lgammaf_r
	.hidden lgammaf_r
	.type lgammaf_r,@function
lgammaf_r:
	jmp __oneapp_old_lgammaf_r@PLT
	.size lgammaf_r,.-lgammaf_r
	.symver __oneapp_old_lgammaf_r,lgammaf_r@GLIBC_2.2.5
	.section .note.GNU-stack,"",@progbits
	.section .note.GNU-stack,"",@progbits
