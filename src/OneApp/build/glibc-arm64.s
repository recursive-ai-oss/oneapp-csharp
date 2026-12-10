# Binds libm functions whose newest glibc release changed the default symbol version to the version every glibc
# since the first one for this architecture still exports. Without it a program linked on a current distribution
# needs that distribution's glibc to start. Each stub is a hidden definition that tail-jumps to the old version,
# so it works for any argument types and leaves the call sites (the runtime's and the app's own) untouched.
# Each is in its own section: the linker drops the stubs and the imports they carry unless something calls them.
	.section .text.oneapp_glibc.acosf,"ax",%progbits
	.globl acosf
	.hidden acosf
	.type acosf,%function
acosf:
	b __oneapp_old_acosf
	.size acosf,.-acosf
	.symver __oneapp_old_acosf,acosf@GLIBC_2.17
	.section .text.oneapp_glibc.acoshf,"ax",%progbits
	.globl acoshf
	.hidden acoshf
	.type acoshf,%function
acoshf:
	b __oneapp_old_acoshf
	.size acoshf,.-acoshf
	.symver __oneapp_old_acoshf,acoshf@GLIBC_2.17
	.section .text.oneapp_glibc.asinf,"ax",%progbits
	.globl asinf
	.hidden asinf
	.type asinf,%function
asinf:
	b __oneapp_old_asinf
	.size asinf,.-asinf
	.symver __oneapp_old_asinf,asinf@GLIBC_2.17
	.section .text.oneapp_glibc.atan2f,"ax",%progbits
	.globl atan2f
	.hidden atan2f
	.type atan2f,%function
atan2f:
	b __oneapp_old_atan2f
	.size atan2f,.-atan2f
	.symver __oneapp_old_atan2f,atan2f@GLIBC_2.17
	.section .text.oneapp_glibc.atanhf,"ax",%progbits
	.globl atanhf
	.hidden atanhf
	.type atanhf,%function
atanhf:
	b __oneapp_old_atanhf
	.size atanhf,.-atanhf
	.symver __oneapp_old_atanhf,atanhf@GLIBC_2.17
	.section .text.oneapp_glibc.coshf,"ax",%progbits
	.globl coshf
	.hidden coshf
	.type coshf,%function
coshf:
	b __oneapp_old_coshf
	.size coshf,.-coshf
	.symver __oneapp_old_coshf,coshf@GLIBC_2.17
	.section .text.oneapp_glibc.sinhf,"ax",%progbits
	.globl sinhf
	.hidden sinhf
	.type sinhf,%function
sinhf:
	b __oneapp_old_sinhf
	.size sinhf,.-sinhf
	.symver __oneapp_old_sinhf,sinhf@GLIBC_2.17
	.section .text.oneapp_glibc.exp10,"ax",%progbits
	.globl exp10
	.hidden exp10
	.type exp10,%function
exp10:
	b __oneapp_old_exp10
	.size exp10,.-exp10
	.symver __oneapp_old_exp10,exp10@GLIBC_2.17
	.section .text.oneapp_glibc.fmod,"ax",%progbits
	.globl fmod
	.hidden fmod
	.type fmod,%function
fmod:
	b __oneapp_old_fmod
	.size fmod,.-fmod
	.symver __oneapp_old_fmod,fmod@GLIBC_2.17
	.section .text.oneapp_glibc.fmodf,"ax",%progbits
	.globl fmodf
	.hidden fmodf
	.type fmodf,%function
fmodf:
	b __oneapp_old_fmodf
	.size fmodf,.-fmodf
	.symver __oneapp_old_fmodf,fmodf@GLIBC_2.17
	.section .text.oneapp_glibc.hypot,"ax",%progbits
	.globl hypot
	.hidden hypot
	.type hypot,%function
hypot:
	b __oneapp_old_hypot
	.size hypot,.-hypot
	.symver __oneapp_old_hypot,hypot@GLIBC_2.17
	.section .text.oneapp_glibc.hypotf,"ax",%progbits
	.globl hypotf
	.hidden hypotf
	.type hypotf,%function
hypotf:
	b __oneapp_old_hypotf
	.size hypotf,.-hypotf
	.symver __oneapp_old_hypotf,hypotf@GLIBC_2.17
	.section .text.oneapp_glibc.j0f,"ax",%progbits
	.globl j0f
	.hidden j0f
	.type j0f,%function
j0f:
	b __oneapp_old_j0f
	.size j0f,.-j0f
	.symver __oneapp_old_j0f,j0f@GLIBC_2.17
	.section .text.oneapp_glibc.j1f,"ax",%progbits
	.globl j1f
	.hidden j1f
	.type j1f,%function
j1f:
	b __oneapp_old_j1f
	.size j1f,.-j1f
	.symver __oneapp_old_j1f,j1f@GLIBC_2.17
	.section .text.oneapp_glibc.jnf,"ax",%progbits
	.globl jnf
	.hidden jnf
	.type jnf,%function
jnf:
	b __oneapp_old_jnf
	.size jnf,.-jnf
	.symver __oneapp_old_jnf,jnf@GLIBC_2.17
	.section .text.oneapp_glibc.y0f,"ax",%progbits
	.globl y0f
	.hidden y0f
	.type y0f,%function
y0f:
	b __oneapp_old_y0f
	.size y0f,.-y0f
	.symver __oneapp_old_y0f,y0f@GLIBC_2.17
	.section .text.oneapp_glibc.y1f,"ax",%progbits
	.globl y1f
	.hidden y1f
	.type y1f,%function
y1f:
	b __oneapp_old_y1f
	.size y1f,.-y1f
	.symver __oneapp_old_y1f,y1f@GLIBC_2.17
	.section .text.oneapp_glibc.ynf,"ax",%progbits
	.globl ynf
	.hidden ynf
	.type ynf,%function
ynf:
	b __oneapp_old_ynf
	.size ynf,.-ynf
	.symver __oneapp_old_ynf,ynf@GLIBC_2.17
	.section .text.oneapp_glibc.log10f,"ax",%progbits
	.globl log10f
	.hidden log10f
	.type log10f,%function
log10f:
	b __oneapp_old_log10f
	.size log10f,.-log10f
	.symver __oneapp_old_log10f,log10f@GLIBC_2.17
	.section .text.oneapp_glibc.remainder,"ax",%progbits
	.globl remainder
	.hidden remainder
	.type remainder,%function
remainder:
	b __oneapp_old_remainder
	.size remainder,.-remainder
	.symver __oneapp_old_remainder,remainder@GLIBC_2.17
	.section .text.oneapp_glibc.remainderf,"ax",%progbits
	.globl remainderf
	.hidden remainderf
	.type remainderf,%function
remainderf:
	b __oneapp_old_remainderf
	.size remainderf,.-remainderf
	.symver __oneapp_old_remainderf,remainderf@GLIBC_2.17
	.section .text.oneapp_glibc.sqrtf,"ax",%progbits
	.globl sqrtf
	.hidden sqrtf
	.type sqrtf,%function
sqrtf:
	b __oneapp_old_sqrtf
	.size sqrtf,.-sqrtf
	.symver __oneapp_old_sqrtf,sqrtf@GLIBC_2.17
	.section .text.oneapp_glibc.tgammaf,"ax",%progbits
	.globl tgammaf
	.hidden tgammaf
	.type tgammaf,%function
tgammaf:
	b __oneapp_old_tgammaf
	.size tgammaf,.-tgammaf
	.symver __oneapp_old_tgammaf,tgammaf@GLIBC_2.17
	.section .text.oneapp_glibc.lgammaf_r,"ax",%progbits
	.globl lgammaf_r
	.hidden lgammaf_r
	.type lgammaf_r,%function
lgammaf_r:
	b __oneapp_old_lgammaf_r
	.size lgammaf_r,.-lgammaf_r
	.symver __oneapp_old_lgammaf_r,lgammaf_r@GLIBC_2.17
	.section .note.GNU-stack,"",%progbits
	.section .note.GNU-stack,"",%progbits
