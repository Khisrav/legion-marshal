{
  const $ = id => document.getElementById(id);
  // One pressed button per group; calls back with the chosen button.
  const choose = (group, done) => group && group.addEventListener('click', e => {
    const picked = e.target.closest('button');
    if (!picked) return;
    group.querySelectorAll('button').forEach(b => b.setAttribute('aria-pressed', b === picked));
    done(picked);
  });

  // Fan curve: real step temperatures and speeds of the Legion Pro 5 16IAX10 CPU fan.
  if ($('temp')) {
    const steps = [40, 65, 68, 71, 75, 80, 90];
    const curves = {
      standard: [1700, 2400, 3200, 3400, 3800, 4300, 5100],
      quiet: [0, 1700, 2100, 2400, 3400, 4300, 5100],
      cool: [2400, 3200, 3400, 3800, 4300, 5100, 5100],
    };
    const x = t => 50 + (t - 40) * 11.6, y = rpm => 230 - rpm / 5500 * 210;
    let curve = curves.quiet;
    const draw = () => {
      const temp = +$('temp').value;
      let rpm = curve[0];
      steps.forEach((s, i) => { if (temp >= s) rpm = curve[i]; });
      let path = `M${x(40)} ${y(curve[0])}`;
      steps.slice(1).forEach((s, i) => { path += `H${x(s)}V${y(curve[i + 1])}`; });
      path += `H${x(95)}`;
      $('line').setAttribute('d', path);
      $('area').setAttribute('d', `${path}V230H${x(40)}Z`);
      $('dot').setAttribute('cx', x(temp));
      $('dot').setAttribute('cy', y(rpm));
      $('t').textContent = `${temp} °C`;
      $('r').textContent = rpm ? `${rpm} RPM` : 'Off';
    };
    $('temp').addEventListener('input', draw);
    choose($('curves'), b => { curve = curves[b.dataset.curve]; draw(); });
    draw();
  }

  choose($('modes'), b => {
    $('watts').textContent = `${b.dataset.w} W`;
    $('boost').textContent = `${b.dataset.b} W`;
    $('wattbar').style.width = `${b.dataset.w / 195 * 100}%`;
    $('boostbar').style.width = `${b.dataset.b / 195 * 100}%`;
  });
  choose($('colors'), b => $('keys').style.setProperty('--k', b.style.getPropertyValue('--c')));
}
