const html=require('fs').readFileSync('comparison.html','utf8');
const scenario={add(){}},rank={add(){}},range={value:'0'},legend={},chart={},cost={};
function Option(){}
scenario.value='j0';rank.value=0;
eval(html.split('<script>')[1].split('</script>')[0]+
 `for(const key of Object.keys(data))for(let r=0;r<5;r++)for(let v of [0,30,120,300]){
 scenario.value=key;rank.value=r;range.value=v;plot();
 if(/NaN|undefined|Infinity/.test(chart.innerHTML+cost.innerHTML))throw Error(key);
 }`);
console.log("ok")
