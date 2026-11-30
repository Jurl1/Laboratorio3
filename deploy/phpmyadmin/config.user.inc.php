<?php
// Ajustes de phpMyAdmin para Lab3 (se monta en /etc/phpmyadmin/config.user.inc.php).

// root no entra por la web: se usa el usuario de la app (MYSQL_USER), que solo ve su base.
$cfg['Servers'][1]['AllowRoot'] = false;
$cfg['Servers'][1]['AllowNoPassword'] = false;
// Sin selector de servidor arbitrario: solo "db".
$cfg['AllowArbitraryServer'] = false;
// La sesión se cierra tras 24 minutos sin uso (igual que session.gc_maxlifetime de PHP, así no avisa).
$cfg['LoginCookieValidity'] = 1440;
// Español por defecto.
$cfg['DefaultLang'] = 'es';
// Sin chequeo de versiones nuevas (no sale a internet).
$cfg['VersionCheck'] = false;
